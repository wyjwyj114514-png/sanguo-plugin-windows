using System;
using System.Collections.Generic;

namespace SanguoPlugin
{
    /// <summary>
    /// High-literary, high-tension verbatim &amp; distilled dialogue bank drawn from the
    /// 84-episode 1994 CCTV《三国演义》 DVD subtitle corpus (22,040 lines, 2,041 high-literary lines).
    /// Zero runtime disk I/O; zero character/state name leakage.
    /// </summary>
    internal static class CorpusBank
    {
        internal sealed class Category
        {
            public readonly string Name;
            public readonly string[] Keywords;
            public readonly string[] Lines;

            public Category(string name, string[] keywords, string[] lines)
            {
                Name = name;
                Keywords = keywords;
                Lines = lines;
            }
        }

        private static readonly Category[] Categories = new Category[]
        {
            new Category(
                "UrgeWait",
                new string[] { "还没", "怎么还", "迟迟", "快", "赶紧", "急", "等", "迟到", "催", "耽搁", "耽误", "来不及", "马上", "抓紧", "现在就", "多久", "半天", "分钟", "小时", "早八", "迟", "赶" },
                new string[]
                {
                    "不求急胜之策，岂非取死之道乎？",
                    "胜利在望，岂能退却？！",
                    "倘若迟误，悔之晚矣！",
                    "早早行动，倘若迟误，如何收场！",
                    "时机紧迫，切不可延误！",
                    "此番迟迟不至，心中岂能安稳？",
                    "今日之约，何以迟迟未见踪影？",
                    "事不宜迟，你我速速行之！",
                    "且莫迁延，以免坐失良机！",
                    "眼看时辰将至，岂可再作耽搁？"
                }),
            new Category(
                "AngerBlame",
                new string[] { "气死", "服了", "离谱", "过分", "凭什么", "怎么这样", "不算数", "放鸽子", "坑", "破", "烂", "垃圾", "烦", "无语", "崩溃", "全没了", "蓝屏", "搞什么", "疯了", "气煞", "岂有此理", "胡说", "蠢", "傻", "怒", "讨厌" },
                new string[]
                {
                    "岂有此理！",
                    "你等匹夫，何足道哉？",
                    "安敢在此耀武扬威？！",
                    "真真气煞我也！",
                    "事到临头，撒手不管？",
                    "今日如若又变卦，岂不惹他人耻笑？",
                    "似这般尔虞我诈，谈何共事？！",
                    "休得在此巧言令色！",
                    "一时侥幸得手，休要如此得意！",
                    "竟敢以讹传讹，坏我大事！",
                    "此等行径，真真令人大失所望！",
                    "不思进取，反讥笑我等，是何道理？"
                }),
            new Category(
                "PersuadeAdvise",
                new string[] { "别", "不要", "记得", "注意", "早点", "熬夜", "小心", "劝", "应该", "最好", "还是", "建议", "早八", "休息", "睡", "带伞", "多喝水", "保重", "切记", "务必", "提醒", "不许", "下次" },
                new string[]
                {
                    "长此以往，必伤贵体，万望多多珍重",
                    "任重道远，岂可造次？",
                    "你不听良言，悔将晚矣！",
                    "岂不闻，天与弗取，反受其咎？",
                    "古人云：一日纵敌，万世之患",
                    "圣人云：名不正则言不顺",
                    "万万不可大意才是啊",
                    "话虽如此说，还是小心为好啊",
                    "君言差矣，正当进取，岂能轻言退却？",
                    "夫凡事预则立，不预则废",
                    "切不可轻率，以免前功尽弃！",
                    "此事万万不可露出破绽"
                }),
            new Category(
                "InviteAsk",
                new string[] { "帮", "带", "拿", "一起", "要不要", "约", "去吗", "吃", "喝", "玩", "爬山", "火锅", "饭", "借", "发我", "给我", "求", "请问", "能不能", "可不可以", "方便", "顺便", "劳" },
                new string[]
                {
                    "今见佳景不可不赏，故邀君小聚一会",
                    "略备薄酒，请君欢饮，若蒙光临，不胜荣幸",
                    "与君结伴同游，岂不美哉？",
                    "倘若不弃，屈尊同行，实为万幸啊",
                    "雪中送炭，肝胆照人！",
                    "获此佳音，不妨小酌畅叙",
                    "久闻高见，今日特来请教，望不吝赐教",
                    "难得清闲，同去散心一游，岂不妙哉？",
                    "请万万不要推辞啊！",
                    "不知尊意如何？"
                }),
            new Category(
                "RefuseDecline",
                new string[] { "不想", "不去了", "算了", "不好意思", "抱歉", "对不起", "没法", "不行", "做不到", "推辞", "没空", "改天", "下次", "太忙", "拒绝", "没看到", "忘了", "错过", "迟到" },
                new string[]
                {
                    "此事断断使不得！",
                    "君言差矣，我实在愧不敢当",
                    "区区薄礼，何足挂齿？",
                    "若用此计，必被天下人耻笑，这如何行得？",
                    "实难相驳，这叫我如何是好啊？",
                    "我并非推辞，实乃力有未逮啊",
                    "何必如此见外？",
                    "纵有美意，实在难以从命，万望海涵",
                    "实在惭愧，多有疏忽",
                    "也罢，此事休要再提"
                }),
            new Category(
                "AgreeDecide",
                new string[] { "行", "好", "好的", "可以", "没问题", "知道了", "收到", "明白", "就这么办", "听你的", "答应", "决定", "同意", "准了", "放心", "稳", "包在我", "成", "妥", "OK", "ok" },
                new string[]
                {
                    "我言既出，安敢失信？",
                    "赴汤蹈火，在所不辞！",
                    "纵然有险，我又有何惧哉？",
                    "所言极是，我自当竭力办妥！",
                    "君既托付，定不负所望！",
                    "甚善！此事易办，就依君言！",
                    "胜败乃兵家常事，岂可因此气馁？",
                    "一言既出，绝不食言！",
                    "纵有万难，亦当一往无前！",
                    "尽管放宽心怀，包在我身上便是！"
                }),
            new Category(
                "DoubtSurprise",
                new string[] { "？", "?", "吗", "呢", "是不是", "莫非", "为什么", "咋", "打不开", "怎么", "难道", "真假", "竟然", "居然", "没想到", "想不到", "真的吗", "确定", "不会吧", "哪有", "不对", "有问题", "权限" },
                new string[]
                {
                    "人人心中皆明，而人人口中皆不说，这是为何矣？",
                    "一震之威，乃至于此！",
                    "哪有这等怪事？",
                    "莫非其中另有隐情乎？",
                    "此言岂不见外？",
                    "岂非天意乎？",
                    "莫不是你记差了不成？",
                    "究有多大所为？",
                    "想不到竟会落得如此窘境！",
                    "此话当真？竟有此事？！"
                }),
            new Category(
                "SighHelpless",
                new string[] { "累", "困", "乏", "熬", "加班", "排队", "差点", "险些", "没吃上", "临时", "改需求", "太难", "无奈", "可惜", "唉", "哎", "难受", "苦", "穷", "倒霉", "怕是要", "只怕", "没办法", "头疼", "心累", "好难" },
                new string[]
                {
                    "即使大势已去，亦当背水一战！",
                    "抚今追昔，谈何容易？！",
                    "非但前功尽弃，亦进退维谷矣！",
                    "事已至此，悔之无用，唯今之计唯有图之",
                    "真真功亏一篑，徒呼奈何呀！",
                    "长叹一声，实乃时运不济也",
                    "绝非一日之功，何其难也！",
                    "虽有雄心，怎奈时势逼人，奈何奈何！",
                    "如若早作筹谋，何至于此？",
                    "此事棘手非常，着实令人忧心哪"
                }),
            new Category(
                "PraiseBanter",
                new string[] { "绝了", "厉害", "牛", "佩服", "高明", "太棒", "开心", "高兴", "哈哈", "笑", "好笑", "不错", "天气", "风景", "舒服", "爽", "有意思", "妙", "真强", "赞", "惊喜", "好消息", "怎么就没想到" },
                new string[]
                {
                    "听君一言，令我拨云见日，茅塞顿开！",
                    "听君一席话，胜读十年书啊！",
                    "言简意赅，寓理于情，真乃绝妙文章！",
                    "区区小技，何足道哉？君之气概世所罕见哪！",
                    "此乃天赐良机，真令人抚掌称快！",
                    "久闻大名，如雷贯耳！",
                    "得君相助，真如鱼得水也！",
                    "妙哉！妙哉！真乃神来之笔！",
                    "好戏尚在后头，拭目以待可也！",
                    "英才盖世，万众仰慕！"
                }),
            new Category(
                "ReasonStrategy",
                new string[] { "第一", "第二", "首先", "其次", "方案", "计划", "安排", "需求", "图书馆", "开会", "PPT", "ppt", "文档", "道理", "因为", "所以", "不过", "但是", "虽然", "如果", "要是", "而且", "顺便", "同时", "方面", "结论", "考虑", "打算", "\n" },
                new string[]
                {
                    "夫军无习练，百不当一；习而练之，一可当百！",
                    "岂不闻运筹帷幄之中，决胜千里之外？",
                    "你只知其一，而不知其二矣！",
                    "单丝不成线，独木难成林哪！",
                    "倘若被占先机，大势则去矣！",
                    "如此行之，岂不事半功倍？",
                    "处事不分轻重，非丈夫也！",
                    "凡事商议停当而行，方保万无一失",
                    "名为权宜，实则关乎大局",
                    "纵然智勇，亦难分身两处，当早作筹谋！"
                })
        };

        // Authentic classical quote lines directly from the 84-episode 1994 CCTV《三国演义》 subtitles.
        private static readonly string[] QuoteLines = new string[]
        {
            "古人云：一日纵敌，万世之患",
            "岂不闻，天与弗取，反受其咎？",
            "圣人云：名不正则言不顺",
            "常言道，良禽择木而栖，贤臣择主而事",
            "岂不闻运筹帷幄之中，决胜千里之外？",
            "夫凡事预则立，不预则废"
        };

        // High-literary, high-tension multi-sentence cadence excerpts (borrowed strictly for rhythm & rhetoric).
        private static readonly string[] Round2Excerpts = new string[]
        {
            "夫言出必行，乃立身之本！方才期约在先，犹自言之凿凿；岂料事到临头，却迟迟不见踪影？倘若有所变故，何不早作通传，反教我空耗光阴、进退维谷乎！",
            "实不相瞒，此事表面视之似如寻常，实则牵一发而动全身！君言虽切，然利害攸关，倘若一时轻忽、草率行事，届时非但前功尽弃，更恐贻笑大方，岂不惜哉！",
            "我原以为胜券在握、万无一失，谁料风云突变，竟于顷刻间生出如此波折！眼下燃眉之急，唯在当机立断、痛定思痛，若再迁延犹疑，大势恐真去矣！"
        };

        private static readonly string[] Round3Excerpts = new string[]
        {
            "岂不闻，信义者，立世之基也！昔日既已约定在先，理当如期而至、各守其分。然如今时辰已逾，竟连只字片语亦无，殊不知坐议立谈易，临事践诺难！长此以往，纵有万般缘由，亦难服众；与其教人徒呼奈何，何不速速现身、明言其故？！",
            "人常言，凡事预则立，不预则废。方今局面看似微末，实则处处暗藏隐忧！倘若人人皆抱侥幸之心，临事推诿、拖沓不决，及至积重难返之日，纵有回天之术，亦恐悔之晚矣！莫非众人果真视此为儿戏，置大局于不顾乎？！",
            "纵观古今成败，何尝不系于毫厘之间？看似一时疏忽，实则祸根早种；表面风平浪静，内里已危机四伏！古人云：“天与弗取，反受其咎。”今之急务，莫过于收起懈怠、即刻筹谋，若再因循旧习，岂不功亏一篑、令亲者痛而仇者快哉！"
        };

        private static readonly string[] Round4Excerpts = new string[]
        {
            "夫世间万事，莫不贵在有始有终、守信如山。昔人处事，纵咫尺之约，亦如临深履薄，唯恐失信于人、贻笑四方。盖因一言既出，驷马难追；寸阴虽短，胜逾千金也！\n\n反观今日之状，既已有言在先，理应未雨绸缪、先期而至；岂料时辰已过、日影渐移，犹自杳无音讯，教人望穿秋水、心急如焚！古人云：“人而无信，不知其可也。”纵有百般苦衷，亦当遣人相告、以释疑窦，安可静坐默然、令故人空自翘首乎？\n\n话虽如此，念及往日交谊，我仍愿信君非刻意相负。惟盼闻此一言，速速移步而来、明言始终，切莫令一场美意，沦为千古遗憾之谈！",
            "自古以来，成大事者贵在洞悉时势、见微知著。天下之患，往往不发于显赫之灾，而萌于寻常之忽。昔之贤者，哪怕毫厘微事，亦必深谋远虑、慎始敬终，非但防患于未然，更在立规矩、肃人心也！\n\n今观眼前之局，其初本非难解之结，特因一时疏懈、彼此迁延，遂至积微成著、棘手非常。若犹自粉饰太平、视若无睹，则非惟一事之失，更恐风气渐靡、百务俱废！圣人云：“名不正则言不顺。”事理既明，岂可再以含糊之辞敷衍塞责？\n\n故依我之见，当此紧要关头，唯当力挽狂澜、当断则断：理清轻重缓急，定下章程时限，各司其职而竭力践之。若是人人皆存此心，纵有千难万阻，亦何愁大事不成哉！"
        };

        private static int StableHash(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < s.Length; i++)
                {
                    hash = hash * 31 + s[i];
                }
                return hash & 0x7fffffff;
            }
        }

        internal static string[] SelectRewriteExemplars(string input)
        {
            string text = (input ?? string.Empty).Trim();
            int seed = StableHash(text);

            int[] scores = new int[Categories.Length];
            for (int c = 0; c < Categories.Length; c++)
            {
                string[] kws = Categories[c].Keywords;
                int sc = 0;
                for (int k = 0; k < kws.Length; k++)
                {
                    if (text.IndexOf(kws[k], StringComparison.Ordinal) >= 0)
                    {
                        sc += (kws[k].Length >= 2) ? 3 : 1;
                    }
                }
                scores[c] = sc;
            }

            // Pick top 2 categories by score.
            int best1 = -1;
            int best2 = -1;
            for (int c = 0; c < Categories.Length; c++)
            {
                if (scores[c] <= 0) continue;
                if (best1 < 0 || scores[c] > scores[best1])
                {
                    best2 = best1;
                    best1 = c;
                }
                else if (best2 < 0 || scores[c] > scores[best2])
                {
                    best2 = c;
                }
            }

            // Neutral fallback: balanced mix of DoubtSurprise and ReasonStrategy.
            if (best1 < 0)
            {
                best1 = 6; // DoubtSurprise
                best2 = 9; // ReasonStrategy
            }
            else if (best2 < 0)
            {
                best2 = (best1 == 9) ? 2 : 9;
            }

            List<string> picked = new List<string>(8);
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            // 4 lines from best1
            AddRotated(Categories[best1].Lines, seed, 4, picked, seen);
            // 2 lines from best2
            AddRotated(Categories[best2].Lines, seed + 5, 2, picked, seen);

            // Include 1 genuine classical quote line for advisory/analytical or longer inputs.
            bool wantQuote = (best1 == 2 || best1 == 9 || best2 == 2 || best2 == 9 || text.Length > 14);
            if (wantQuote)
            {
                string q = QuoteLines[seed % QuoteLines.Length];
                if (seen.Add(q))
                {
                    picked.Add(q);
                }
            }

            // Top up to 7 lines from ReasonStrategy or DoubtSurprise for rich literary cadence.
            if (picked.Count < 7)
            {
                AddRotated(Categories[9].Lines, seed + 3, 7 - picked.Count, picked, seen);
            }
            if (picked.Count < 6)
            {
                AddRotated(Categories[6].Lines, seed + 7, 6 - picked.Count, picked, seen);
            }

            return picked.ToArray();
        }

        private static void AddRotated(string[] pool, int seed, int count, List<string> target, HashSet<string> seen)
        {
            if (pool == null || pool.Length == 0 || count <= 0) return;
            int added = 0;
            int start = seed % pool.Length;
            for (int i = 0; i < pool.Length && added < count; i++)
            {
                string line = pool[(start + i * 2) % pool.Length];
                if (seen.Add(line))
                {
                    target.Add(line);
                    added++;
                }
            }
            if (added < count)
            {
                for (int i = 0; i < pool.Length && added < count; i++)
                {
                    string line = pool[(start + i) % pool.Length];
                    if (seen.Add(line))
                    {
                        target.Add(line);
                        added++;
                    }
                }
            }
        }

        internal static string SelectExpansionExemplar(int nextRound, string root)
        {
            int seed = StableHash(root ?? string.Empty);
            if (nextRound <= 2)
            {
                return Round2Excerpts[seed % Round2Excerpts.Length];
            }
            if (nextRound == 3)
            {
                return Round3Excerpts[seed % Round3Excerpts.Length];
            }
            return Round4Excerpts[seed % Round4Excerpts.Length];
        }
    }
}
