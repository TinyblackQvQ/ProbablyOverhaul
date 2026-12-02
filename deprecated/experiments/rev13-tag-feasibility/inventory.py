from collections import Counter, defaultdict
from pathlib import Path
import re

archive = Path(__file__).resolve().parents[2]
root = archive.parent
rows = [line.split("\t") for line in (Path(__file__).parent / "calls.tsv").read_text(encoding="utf-8-sig").splitlines()]
fixed, expressions = defaultdict(list), defaultdict(list)
for mode, key, endpoint, site in rows:
    (expressions if mode == "expr" else fixed)[key].append((endpoint, site))
assert len(fixed) == 824 and len(expressions) == 164 and sum(map(len, expressions.values())) == 577

def code(text):
    return "`" + text.replace("|", "\\|") + "`"

def table(groups, order):
    for key in order:
        calls = groups[key]
        names = "、".join(map(code, sorted({name for name, site in calls})))
        yield f"| {code(key)} | {names} | {len(calls)} | {code(calls[0][1])} |"

lines = """# REV13 原版 Tag 键与使用入口

[Tag 端点适配状态与可行性对照](tags.md)

本表用于从旧键定位其生产方和消费方。2026-12-01 对 REV13 基线的 947 个 C# 文件按方法签名解析，记录了 5,029 处调用。表中数字是源码调用位置数，不代表每帧调用量、可达物品数或已支持的键数。文件定位均相对 REV13 反编译源码根目录。

统计 `GameItem` 和 `TagSystem` 的 `IsTag`、`IsOneOfTags`、`GetTag`、`GetTagReadonly`、`ModifyTag`、`EnableTag`、`DisableTag`、`SetEnableDisableTag`、`ToggleTag` 以及 `ItemStateModifier.Create` 的键参数。通过 Roslyn 解析实际方法和参数的编译期常量，枚举按原版规则编码。直接访问字典或字段、只在资源文件中保存的键、外部模组自造的键不在此统计内。只读副本、可变引用、基础状态和有效状态的区别见端点页。

## 固定键

4,452 处调用可以在调用处直接确定键值，涉及 821 个字符串键和 3 个枚举编码键。右栏给出每个键的一处源码位置，入口列汇总扫描到的全部方法。拿到可变引用后的具体读写需查看调用方。

| 原版键 | 使用入口 | 调用处数 | 示例位置 |
|---|---|---:|---|""".splitlines()
lines += list(table(fixed, sorted(fixed)))
lines += """

## 由定义生成的液体键

`Liquid.InitLiquid` 中有 36 个内置液体标识。`Liquid.SetIdentifier` 按定义生成下列两组键，`GetCurrentPartFromId` 通过液体表取回当前组分键。这些派生值单独列出，与上表可能重叠。表中位置对应设置标识的代码，各键实际使用的操作见调用方。

| 液体标识 | 组分键 | 当前组分键 | 定义位置 |
|---|---|---|---|""".splitlines()
liquid = (root / "dist/baselines/rev13-src/Liquid.cs").read_text(encoding="utf-8-sig")
ids = []
for i, line in enumerate(liquid.splitlines(), 1):
    match = re.search(r'\bliquid\d*\.SetIdentifier\("([^"]+)"\);', line)
    if match:
        ids.append((match[1], i))
assert len(dict(ids)) == 36
for key, line in sorted(ids):
    lines.append("| " + " | ".join(map(code, (key, "PART_"+key.upper(), "CURRENT_PART_"+key.upper(), f"Liquid.cs:{line}"))) + " |")
lines += """

## 调用处无法按常量确定的键

577 处调用的键参数来自字段、方法结果、拼接、集合或上层传参。以下按表达式文本汇总为 164 行，同名局部变量可能来自不同作用域。一些字段在 REV13 中有已知初始值，例如 `GameCharacterItem.TAG_NOT_PURCHASED` 初始为 `not_purchased`，但它本身可写。对于列表下标、遗传性状和模组传入的任意字符串，实际键集合由运行数据决定。

| 原版键参数表达式 | 使用入口 | 调用处数 | 示例位置 |
|---|---|---:|---|""".splitlines()
lines += list(table(expressions, sorted(expressions, key=lambda k: (-len(expressions[k]), k))))
(archive / "docs/vanilla-api/tag-keys.md").write_bytes(("\n".join(lines) + "\n").encode("utf-8"))
