#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""以新 HAP 为基底，把 arm64-v8a 原生库同步为工作区里的authoritative版本。

hvigor 打包可能用缓存里的旧 so；这里用 entry/libs/arm64-v8a/ 的当前产物覆盖
同名条目，并补进 HAP 里缺失的 so。x86_64 条目保持原样，同一 HAP 兼容模拟器。
"""
import pathlib
import sys
import zipfile

BASE = pathlib.Path(r'C:\Users\z3306\DevEcoStudioProjects\MyApplication\entry\build\default\outputs\default\entry-default-unsigned.hap')
LIBDIR = pathlib.Path(r'C:\Users\z3306\DevEcoStudioProjects\MyApplication\entry\libs\arm64-v8a')
OUT = pathlib.Path(r'C:\Users\z3306\WorkBuddy\2026-11-08-09-27-24\output\sign-local\arm64-unsigned.hap')
PREFIX = 'libs/arm64-v8a/'


def main():
    if not BASE.exists():
        raise SystemExit(f'找不到基底 HAP: {BASE}')
    authoritative = {p.name: p.read_bytes() for p in LIBDIR.glob('*.so')}
    if not authoritative:
        raise SystemExit(f'{LIBDIR} 下没有 arm64 so')

    replaced, added = [], []
    with zipfile.ZipFile(BASE) as src, zipfile.ZipFile(OUT, 'w') as dst:
        seen = set()
        for info in src.infolist():
            data = src.read(info.filename)
            if info.filename.startswith(PREFIX):
                name = info.filename[len(PREFIX):]
                seen.add(name)
                if name in authoritative and authoritative[name] != data:
                    replaced.append((name, len(data), len(authoritative[name])))
                    data = authoritative[name]
            zi = zipfile.ZipInfo(info.filename, date_time=info.date_time)
            zi.compress_type = info.compress_type
            zi.external_attr = info.external_attr
            dst.writestr(zi, data)
        # 补进 HAP 里缺失的 arm64 so
        for name, data in sorted(authoritative.items()):
            if name not in seen:
                added.append((name, len(data)))
                zi = zipfile.ZipInfo(PREFIX + name)
                zi.compress_type = zipfile.ZIP_DEFLATED
                zi.external_attr = 0o644 << 16
                dst.writestr(zi, data)

    print(f'{len(replaced)} 个 arm64 so 被替换：')
    for name, old, new in replaced:
        print(f'  {name}: {old:,} -> {new:,}')
    print(f'{len(added)} 个 arm64 so 被补进：')
    for name, size in added:
        print(f'  {name}: {size:,}')

    with zipfile.ZipFile(OUT) as z:
        names = z.namelist()
        need = 'libs/arm64-v8a/libmain.so'
        print('arm64 libmain 存在:', need in names)
        bad = [n for n in names if n.startswith(PREFIX) and n.endswith('.so')
               and z.getinfo(n).file_size < 1000]
        print('可疑空 so:', bad or '无')
        mj = z.read('module.json').decode()
        print('FileOpen 声明:', mj.count('FileOpen'))
        print('INTERNET 权限:', 'ohos.permission.INTERNET' in mj)
    print('out:', OUT)


if __name__ == '__main__':
    sys.exit(main())
