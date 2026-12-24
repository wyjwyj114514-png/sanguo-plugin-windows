#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Download, extract, and analyze the 84-episode 1994 CCTV《三国演义》 ASS subtitle corpus."""

from __future__ import annotations

import io
import json
import os
import re
import urllib.request
import zipfile
from collections import Counter
from pathlib import Path

ZIP_URL = (
    "https://assrt.net/download/667182/"
    "%E4%B8%89%E5%9B%BD%E6%BC%94%E4%B9%8904%E5%8F%A4%E4%B9%A6%E9%A6%96%E7%89%88%E5%8E%9F%E7%9B%98.zip"
)
REFERER = "https://assrt.net/xml/sub/667/667182.xml"

ROOT = Path(__file__).resolve().parent.parent
CORPUS_DIR = ROOT / "corpus"
RAW_DIR = CORPUS_DIR / "raw"
ZIP_PATH = RAW_DIR / "sanguo1994_dvd_ass.zip"
JSONL_PATH = CORPUS_DIR / "sanguo1994_all_lines.jsonl"
REPORT_PATH = CORPUS_DIR / "style_report.md"

SKIP_STYLE_KEYS = ("song", "lyric", "title", "op", "ed", "note", "credit")

# Names / titles / places to filter out for leakage-free general dialogue exemplars.
HEAVY_NAMES = (
    "曹操", "曹贼", "曹公", "曹孟德", "曹阿瞒", "孟德", "阿瞒", "曹丕", "曹叡", "曹真", "曹爽", "曹洪", "曹仁", "曹休",
    "刘备", "玄德", "刘皇叔", "皇叔", "刘豫州", "刘使君", "刘禅", "阿斗", "刘表", "刘璋", "刘焉", "刘协", "刘琦", "刘封",
    "关羽", "关公", "云长", "关某", "关将军", "张飞", "翼德", "张屠夫", "赵云", "子龙", "马超", "孟起", "黄忠", "汉升",
    "诸葛", "孔明", "卧龙", "亮", "庞统", "士元", "凤雏", "徐庶", "元直", "姜维", "伯约", "魏延", "文长", "法正", "马谡",
    "周瑜", "公瑾", "大都督", "鲁肃", "子敬", "吕蒙", "子明", "陆逊", "伯言", "孙权", "仲谋", "吴侯", "孙策", "伯符", "孙坚", "黄盖", "公覆", "甘宁", "兴霸", "张昭", "子布", "周仓", "关平", "庞德",
    "司马", "仲达", "宣王", "太傅", "邓艾", "钟会", "郭嘉", "荀彧", "荀攸", "程昱", "贾诩", "夏侯", "张辽", "张郃", "徐晃", "许褚", "典韦", "于禁", "乐进", "王朗",
    "董卓", "吕布", "奉先", "貂蝉", "王允", "袁绍", "本初", "袁术", "颜良", "文丑", "田丰", "沮授", "公孙瓒", "韩遂", "马腾", "孟获", "祝融", "华佗", "左慈", "督邮", "蔡中", "蔡和", "蔡瑁", "朱灵", "路昭", "蒋干", "华雄", "李儒", "李傕", "郭汜", "陈宫", "高顺", "吕伯奢", "献帝", "灵帝", "少帝", "汉室", "汉贼", "大汉", "汉朝", "魏", "蜀", "吴", "江东", "荆州", "益州", "西川", "徐州", "许都", "许昌", "洛阳", "长安", "南阳", "隆中", "赤壁", "新野", "襄阳", "宛城", "冀县", "天水", "上邽", "南安", "江夏", "夏口", "樊城", "麦城", "祁山", "街亭", "五丈原", "白帝城", "汉中", "成都", "建业", "柴桑", "官渡", "逍遥津", "长坂坡", "定军山", "夷陵", "猇亭", "虎牢关", "潼关", "乌巢", "博望", "淮南", "河北", "西凉", "东吴", "南蛮", "中原", "涿郡", "涿县",
    "丞相", "主公", "陛下", "天子", "皇上", "大王", "太后", "娘娘", "将军", "都督", "太守", "使君", "校尉", "侍郎", "刺史", "军师", "末将", "臣", "孤", "朕", "寡人", "贼兵", "敌军", "曹军", "蜀军", "吴军", "大军", "三军", "兵马", "人马", "军士", "将士", "城池", "城门", "营寨", "水寨", "粮草", "押粮", "玉玺", "诏书", "密诏", "黄巾", "阉宦", "起义", "出征", "征讨", "北伐", "南征", "攻打", "袭", "斩", "杀", "擒", "降", "诈降", "偷袭", "劫寨", "埋伏", "火攻", "战船", "吊桥", "兵器", "青釭", "赤兔", "方天", "青龙",
)

# Looser filter for multi-sentence expansion speeches (only drop raw plot trivia if needed, keep cadence).
CATEGORIES = {
    "UrgeWait": [
        "为何还不", "怎的还不", "快", "速速", "迟", "等候", "久候", "等", "迟迟", "耽搁", "耽误", "赶快", "莫要再", "莫再", "还等什么", "立候", "已候", "苦等", "何必再等", "不早了", "催", "催促", "拖延", "速去", "速回", "急", "来不及", "眼看",
    ],
    "AngerBlame": [
        "岂有此理", "住口", "混账", "可恶", "放肆", "胡说", "休得", "休要", "真真", "好大胆", "狂妄", "竟敢", "大胆", "荒唐", "可笑", "无耻", "撒手不管", "出尔反尔", "糊涂", "不自量力", "气煞", "欺人太甚", "胡言乱语", "猖狂", "不识", "岂能如此", "太过分", "粗鄙", "饶舌", "傲慢",
    ],
    "PersuadeAdvise": [
        "古人云", "常言道", "圣人云", "俗话说", "切莫", "切勿", "切记", "不可", "万万不可", "万万", "劝", "还是", "不如", "不妨", "何不", "三思", "慎重", "顾全", "大局", "早作", "留意", "当心", "小心", "歇息", "保重", "莫非", "以免", "免得", "为妙", "为上", "不迟", "急不得", "焦躁",
    ],
    "InviteAsk": [
        "可愿", "有劳", "拜托", "请教", "见教", "赐教", "特来", "相请", "相邀", "同行", "同去", "共饮", "小酌", "一叙", "一会", "相见", "请坐", "不妨", "赏光", "赏脸", "帮忙", "帮我", "劳烦", "劳你", "不知可否", "能否", "可否", "借", "还望", "望你", "求你", "请",
    ],
    "RefuseDecline": [
        "恕难", "实难", "不敢", "愧不敢当", "使不得", "万万使不得", "不便", "推辞", "另请高明", "无能为力", "实在不能", "办不到", "难从命", "折煞", "惭愧", "对不住", "实在对不住", "多有冒犯", "疏懒", "才疏", "不敢当", "罢了", "也罢", "不必", "不用", "何必", "算了", "告辞", "失陪", "无妨",
    ],
    "AgreeDecide": [
        "甚好", "好极了", "大善", "就依", "依你", "正是", "正是如此", "极是", "所言极是", "言之有理", "有理", "不错", "当真", "一言为定", "就这么办", "且依", "照办", "领命", "记下", "记住了", "准", "行", "可以", "没问题", "包在我", "自然", "那当然", "放心", "宽心", "不必多虑", "且慢",
    ],
    "DoubtSurprise": [
        "莫非", "莫不是", "难道", "何故", "何以", "如何", "怎的", "怎么", "竟", "竟然", "想不到", "没想到", "当真", "果真", "不会吧", "岂不是", "此话当真", "这话", "不知", "究竟", "到底", "为什么", "怪事", "蹊跷", "真假", "？", "?",
    ],
    "SighHelpless": [
        "唉", "哎", "无奈", "实不相瞒", "事已至此", "事到临头", "无可奈何", "也罢", "罢了", "算了", "疲乏", "倦", "困", "辛苦", "难呀", "难啊", "可惜", "遗憾", "只怕", "恐怕", "进退两难", "真是不易", "太难", "没办法", "没法", "累", "熬", "苦", "叹", "何苦", "岂不",
    ],
    "PraiseBanter": [
        "哈哈", "哈哈哈", "佩服", "敬佩", "高见", "妙计", "绝妙", "痛快", "快哉", "好汉", "英才", "高明", "了不得", "难得", "不易", "不错", "好", "真棒", "果然", "如雷贯耳", "久闻", "幸会", "好久不见", "客气", "哪里的话", "好说", "玩笑", "说笑", "见笑", "喜", "乐", "畅快", "有趣", "奇妙",
    ],
    "ReasonStrategy": [
        "依我看", "依我之见", "话虽如此", "虽说", "既然", "既如此", "况且", "再说", "然而", "不过", "只是", "可是", "名为", "实则", "非惟", "抑亦", "第一", "第二", "首先", "其次", "其一", "其二", "利弊", "得失", "打算", "计策", "良策", "妥当", "周密", "周全", "切记", "务必", "绝非", "一日之功", "预则立", "轻重", "缓急", "局面", "情形", "分寸", "道理",
    ],
}

CADENCE_MARKERS = (
    "啊", "呀", "呢", "吧", "吗", "哪", "矣", "也", "哉", "乎", "耳", "罢了", "而已", "不成",
    "岂", "莫非", "莫不是", "难道", "何故", "何以", "如何", "怎的", "怎能", "怎敢", "何必",
    "实不相瞒", "事已至此", "事到临头", "话虽如此", "既如此", "原以为", "没想到", "想不到",
    "莫说是", "就是", "非", "抑亦", "古人云", "常言道", "圣人云", "俗话说", "正所谓",
    "依我看", "依我之见", "所言极是", "言之有理", "正是如此", "甚好", "无妨", "不妨",
    "万万", "切莫", "切勿", "休得", "休要", "使不得", "不可", "不必", "不敢", "不知",
    "方才", "如今", "眼下", "此番", "此事", "果然", "想必", "只怕", "恐怕", "实在", "真是", "真真",
    "也罢", "且慢", "住口", "折煞", "有劳", "对不住", "告辞", "不迟", "绝非",
)


def download_zip() -> None:
    RAW_DIR.mkdir(parents=True, exist_ok=True)
    if ZIP_PATH.exists() and ZIP_PATH.stat().st_size > 100_000:
        print(f"Using cached zip: {ZIP_PATH} ({ZIP_PATH.stat().st_size:,} bytes)")
        return
    req = urllib.request.Request(
        ZIP_URL,
        headers={
            "User-Agent": (
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) "
                "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36"
            ),
            "Referer": REFERER,
        },
    )
    with urllib.request.urlopen(req, timeout=30) as resp:
        data = resp.read()
    ZIP_PATH.write_bytes(data)
    print(f"Downloaded zip: {ZIP_PATH} ({len(data):,} bytes)")


def decode_zip_name(raw_name: str) -> str:
    try:
        return raw_name.encode("cp437").decode("utf-8")
    except Exception:
        return raw_name


def parse_ass_lines(raw_bytes: bytes) -> list[str]:
    txt = None
    for enc in ("utf-8-sig", "utf-16", "gb18030"):
        try:
            txt = raw_bytes.decode(enc)
            break
        except Exception:
            continue
    if not txt:
        return []
    out: list[str] = []
    for line in txt.splitlines():
        if not line.startswith("Dialogue:"):
            continue
        parts = line.split(",", 9)
        if len(parts) < 10:
            continue
        style = parts[3].strip().lower()
        if any(k in style for k in SKIP_STYLE_KEYS):
            continue
        text = re.sub(r"\{[^}]*\}", "", parts[9])
        text = text.replace("\\N", " ").replace("\\n", " ").replace("\\h", " ")
        text = re.sub(r"\s+", " ", text).strip()
        if not text:
            continue
        if text.startswith(("注:", "注：", "编者注", "字幕")):
            continue
        out.append(text)
    return out


def has_heavy_name(text: str) -> bool:
    for w in HEAVY_NAMES:
        if w in text:
            return True
    return False


def cadence_score(text: str) -> int:
    sc = 0
    for m in CADENCE_MARKERS:
        if m in text:
            sc += 2
    if any(p in text for p in ("？", "?", "！", "!", "…")):
        sc += 1
    if 8 <= len(text) <= 28:
        sc += 3
    elif 29 <= len(text) <= 40:
        sc += 1
    else:
        sc -= 2
    if " " in text:
        # Lines combining two speakers often have mid-line spaces; slightly penalize
        sc -= 1
    return sc


def main() -> None:
    download_zip()
    CORPUS_DIR.mkdir(parents=True, exist_ok=True)
    zf = zipfile.ZipFile(ZIP_PATH, "r")
    episodes: list[tuple[int, str, list[str]]] = []

    for info in zf.infolist():
        if info.filename.startswith("__MACOSX") or not info.filename.lower().endswith(".ass"):
            continue
        fname = decode_zip_name(info.filename)
        m = re.search(r"_(\d+)\.([^/]+)\.chs\.ass$", fname, re.I)
        ep_num = int(m.group(1)) if m else 0
        title = m.group(2) if m else fname
        lines = parse_ass_lines(zf.read(info.filename))
        episodes.append((ep_num, title, lines))

    episodes.sort(key=lambda x: x[0])

    total_lines = 0
    total_chars = 0
    all_records: list[dict] = []
    with JSONL_PATH.open("w", encoding="utf-8") as fw:
        for ep_num, title, lines in episodes:
            for l in lines:
                rec = {"ep": ep_num, "title": title, "text": l}
                fw.write(json.dumps(rec, ensure_ascii=False) + "\n")
                all_records.append(rec)
                total_lines += 1
                total_chars += len(l)

    full_text = "\n".join(r["text"] for r in all_records)
    print(f"Episodes: {len(episodes)}, Lines: {total_lines:,}, Chars: {total_chars:,}")

    # Statistics
    self_words = ["我", "某", "吾", "在下", "孤", "俺", "老夫", "小人", "臣", "末将", "愚兄", "愚弟", "学生"]
    addr_words = [
        "先生", "将军", "主公", "兄长", "大哥", "三弟", "二哥", "兄弟", "贤弟",
        "诸位", "诸公", "足下", "各位", "公等", "朋友", "仁兄", "老弟", "兄台", "老兄", "阁下",
    ]
    banned_check = ["兄台", "老兄", "阁下", "劳驾", "抱歉", "某家", "围炉沸鼎", "食肆", "藏书阁"]
    modal_words = ["啊", "也", "呀", "吧", "矣", "呢", "吗", "不成", " ear", "耳", "哉", "乎", "而已", "罢了", "哪"]
    opener_words = [
        "如何", "不可", "不知", "不必", "不敢", "竟", "如今", "只是", "此事", "岂能", "岂不", "莫非",
        "何故", "告辞", "真是", "怎能", "不过", "果然", "正是", "何必", "实在", "此番", "难道", "万万",
        "可是", "极是", "既然", "所言极是", "甚好", "有劳", "无妨", "不妨", "且慢", "也罢", "话虽如此",
        "实不相瞒", "事已至此", "事到临头", "既如此", "莫不是", "原以为", "没想到", "绝非", "不迟",
        "古人云", "常言道", "圣人云", "俗话说", "正所谓", "岂有此理", "对不住", "使不得", "依我看", "依我之见",
    ]

    # Quote lines
    quote_lines = [
        r for r in all_records
        if any(k in r["text"] for k in ("古人云", "古人说", "常言道", "常言说", "圣人云", "俗话说", "兵法云", "兵法有云", "正所谓"))
    ]

    # Build style report
    md: list[str] = [
        "# 1994 CCTV《三国演义》全84集原盘字幕语料分析报告",
        "",
        f"- **来源**: `{ZIP_URL}`",
        f"- **集数**: {len(episodes)} 集",
        f"- **有效台词行数**: {total_lines:,} 行",
        f"- **总字符数**: {total_chars:,} 字",
        "",
        "## 一、自称词频",
        "",
        "| 词 | 频次 |",
        "|---|---:|",
    ]
    for w in self_words:
        md.append(f"| {w} | {full_text.count(w)} |")

    md += ["", "## 二、称呼词频", "", "| 词 | 频次 |", "|---|---:|"]
    for w in addr_words:
        md.append(f"| {w} | {full_text.count(w)} |")

    md += ["", "## 三、非94剧/AI伪古风违和词核查（应禁用）", "", "| 词 | 频次 |", "|---|---:|"]
    for w in banned_check:
        md.append(f"| {w} | {full_text.count(w)} |")

    md += ["", "## 四、语气词频", "", "| 词 | 频次 |", "|---|---:|"]
    for w in modal_words:
        if w.strip() != w:
            continue
        md.append(f"| {w} | {full_text.count(w)} |")

    md += ["", "## 五、高频句式连接词与口吻词", "", "| 词 | 频次 |", "|---|---:|"]
    for w in sorted(opener_words, key=lambda x: -full_text.count(x)):
        md.append(f"| {w} | {full_text.count(w)} |")

    md += ["", "## 六、原剧经典引语行（古人云 / 常言道 / 圣人云 / 俗话说 / 正所谓）", ""]
    for r in quote_lines:
        md.append(f"- EP{r['ep']:02d}《{r['title']}》：{r['text']}")

    # Top syntactic openers (bigrams/trigrams at line start)
    starts = Counter()
    for r in all_records:
        t = r["text"].lstrip("“\"‘'")
        if len(t) >= 4:
            for k in ("实不相瞒", "事已至此", "事到临头", "话虽如此", "既如此", "原以为", "我原以为", "照这般", "依我看", "依我之见", "岂有此理", "莫不是", "难道", "莫非", "何不", "不如", "不必", "不敢", "万万", "且慢", "也罢", "罢了", "休得", "休要"):
                if t.startswith(k):
                    starts[k] += 1
    md += ["", "## 七、高频句首起势词", "", "| 起势词 | 句首次数 |", "|---|---:|"]
    for k, v in starts.most_common():
        md.append(f"| {k} | {v} |")

    # Curated clean candidate lines per category
    md += ["", "## 八、去人名/低污染精选候选台词池（10类）", ""]
    print("\n=== CURATED CLEAN CANDIDATES PER CATEGORY ===")
    seen_global: set[str] = set()
    for cat, kws in CATEGORIES.items():
        cands = []
        for r in all_records:
            t = r["text"]
            if len(t) < 6 or len(t) > 42:
                continue
            if has_heavy_name(t):
                continue
            # Require at least one keyword hit
            hits = sum(1 for kw in kws if kw in t)
            if hits == 0:
                continue
            # Skip fragmented ellipsis starts or obvious subtitle artifacts
            if t.startswith(("…", "—", "-", "·", "（", "(")):
                continue
            sc = hits * 3 + cadence_score(t)
            cands.append((sc, r["ep"], t))
        # Deduplicate & sort
        cands.sort(key=lambda x: (-x[0], x[1]))
        picked = []
        local_seen = set()
        for sc, ep, t in cands:
            if t in local_seen or t in seen_global:
                continue
            local_seen.add(t)
            picked.append((sc, ep, t))
            if len(picked) >= 24:
                break
        for _, _, t in picked[:12]:
            seen_global.add(t)
        md.append(f"### {cat} ({len(picked)} candidates)")
        print(f"\n--- {cat} ---")
        for sc, ep, t in picked[:18]:
            md.append(f"- [EP{ep:02d}|sc={sc}] {t}")
            print(f"  [EP{ep:02d}|sc={sc}] {t}")

    # Extract multi-sentence continuous speech blocks from key episodes for expansion
    ep_lines: dict[int, tuple[str, list[str]]] = {ep: (title, ls) for ep, title, ls in episodes}
    md += ["", "## 九、多句长陈词扩写参考候选片段", ""]
    print("\n=== MULTI-SENTENCE SPEECH EXCERPTS ===")
    for ep, s, e, label in [
        (35, 130, 175, "EP35苦肉计-黄盖陈词"),
        (30, 80, 140, "EP30舌战群儒"),
        (27, 110, 175, "EP27三顾茅庐-隆中对"),
        (14, 155, 200, "EP14煮酒论英雄"),
        (69, 130, 185, "EP69收姜维"),
        (1, 50, 120, "EP01桃园结义"),
    ]:
        if ep in ep_lines:
            title, ls = ep_lines[ep]
            chunk = " / ".join(ls[s:min(e, len(ls))])
            md.append(f"### {label} (EP{ep:02d}《{title}》[{s}:{e}])")
            md.append(f"> {chunk}")
            md.append("")
            print(f"\n*** {label} [{s}:{e}] ***")
            for idx in range(s, min(e, len(ls))):
                print(f"  {idx}: {ls[idx]}")

    REPORT_PATH.write_text("\n".join(md), encoding="utf-8")
    print(f"\nSaved: {JSONL_PATH}")
    print(f"Saved: {REPORT_PATH}")


if __name__ == "__main__":
    main()
