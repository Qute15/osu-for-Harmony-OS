// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
//
// OHOS counterpart of osu.Android.OsuGameAndroid, stripped of Android-only
// PackageInfo / orientation / battery APIs (M4 will re-add equivalents).

using System;
using System.Collections.Generic;
using System.IO;
using osu.Framework.Platform;
using osu.Game;
using osuTK;

namespace osu.OHOS
{
    public partial class OsuGameOHOS : OsuGame
    {
        // 交给上游 OsuGameBase.Import(params string[]) 按扩展名分发：
        // .osz/.osu/.osb → BeatmapManager，.osk → SkinManager。
        private static readonly string[] handledExtensions = { ".osz", ".osu", ".osb", ".osk" };

        // ContinueWith 在线程池回调，轮询在 update 线程，访问要加锁；
        // 这样同一个文件在导入期间不会被重复提交。
        private readonly HashSet<string> inFlightImports = new HashSet<string>();

        public override Vector2 ScalingContainerTargetDrawSize
            => new Vector2(1024, 1024 * DrawHeight / DrawWidth);

        public OsuGameOHOS()
            : base(null)
        {
        }

        public override void SetHost(GameHost host)
        {
            base.SetHost(host);
            host.Window.CursorState |= CursorState.Hidden;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // base.LoadComplete() 里才把各 importer 的 notification/present 回调接好，
            // 所以导入必须排到之后再跑；Scheduler 同时保证我们在 update 线程上。
            Scheduler.AddOnce(importStagedArchives);

            // 运行中从文件管理器「用本应用打开」投递的文件不会重新走 LoadComplete。
            // 每 3 秒轮询一次落地目录，实现热导入（无 SDL DROPFILE 依赖）。
            Scheduler.AddDelayed(importStagedArchives, 3000, true);
        }

        /// <summary>
        /// OHOS 上没有桌面版的「拖 .osz 进窗口」，也没有 AOT 侧可直接调的文件选择器；
        /// 因此采用落地目录约定：ArkTS 把外部文件复制进 <c>files/osu/import/</c>，
        /// 这里扫一遍并交给上游统一 Import()。成功后写 .done 标记，避免重复导入。
        /// </summary>
        private void importStagedArchives()
        {
            string dir = findImportDirectory();
            if (string.IsNullOrEmpty(dir))
            {
                OHOSLog.Warn("beatmap/skin import: no staging directory found (ArkTS side did not create it?)");
                return;
            }

            string[] archives;
            try
            {
                var pending = new List<string>();
                foreach (string path in Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    bool handled = false;
                    foreach (string candidate in handledExtensions)
                    {
                        if (ext == candidate)
                        {
                            handled = true;
                            break;
                        }
                    }

                    if (!handled)
                        continue;

                    // 归档（.osz/.osk）成功后上游会删源文件，但单个 .osu/.osb
                    // 不会删；没有这个检查会被轮询每 3 秒重复提交一次。
                    if (File.Exists(path + ".done"))
                        continue;

                    lock (inFlightImports)
                    {
                        if (inFlightImports.Contains(path))
                            continue;
                        inFlightImports.Add(path);
                    }

                    pending.Add(path);
                }

                archives = pending.ToArray();
            }
            catch (Exception ex)
            {
                OHOSLog.Error($"beatmap/skin import: cannot list {dir}: {ex.Message}");
                return;
            }

            if (archives.Length == 0)
                return;

            OHOSLog.Info($"beatmap/skin import: {archives.Length} archive(s) found in {dir}");

            foreach (string path in archives)
            {
                try
                {
                    OHOSLog.Info($"beatmap/skin import: submitting {Path.GetFileName(path)}");
                    Import(new[] { path }).ContinueWith(task =>
                    {
                        try
                        {
                            // 上游 importer 成功后会删掉源文件（ImportTask.DeleteFile），
                            // 所以写独立的 .done 标记，ArkTS 侧据此不再重复投递样本。
                            string status = task.IsFaulted ? $"FAILED {task.Exception}" : "OK";
                            File.WriteAllText(path + ".done", status);
                            OHOSLog.Info($"beatmap/skin import finished: {Path.GetFileName(path)} ({status})");
                        }
                        catch (Exception ex)
                        {
                            OHOSLog.Warn($"beatmap/skin import: write done-marker failed: {ex.Message}");
                        }
                        finally
                        {
                            lock (inFlightImports)
                                inFlightImports.Remove(path);
                        }
                    });
                }
                catch (Exception ex)
                {
                    lock (inFlightImports)
                        inFlightImports.Remove(path);
                    OHOSLog.Error($"beatmap/skin import: submit failed for {path}: {ex}");
                }
            }
        }

        private static string findImportDirectory()
        {
            // ArkTS 会把真实路径写进这个 manifest，避免我们猜 el1/el2/haps 布局。
            string[] manifests =
            {
                "/data/storage/el2/base/haps/entry/files/osu/import/import-dir.txt",
                "/data/storage/el2/base/files/osu/import/import-dir.txt",
            };

            foreach (string manifest in manifests)
            {
                try
                {
                    if (!File.Exists(manifest))
                        continue;

                    string dir = File.ReadAllText(manifest).Trim();
                    if (Directory.Exists(dir))
                        return dir;
                }
                catch (Exception ex)
                {
                    OHOSLog.Warn($"beatmap/skin import: read {manifest} failed: {ex.Message}");
                }
            }

            foreach (string fallback in manifests)
            {
                string dir = Path.GetDirectoryName(fallback);
                if (Directory.Exists(dir))
                    return dir;
            }

            return null;
        }
    }
}
