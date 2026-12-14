using System;
using System.Globalization;

namespace PetitBuy
{
    internal static class MessageRules
    {
        // 将 ASCII 的 1/199 和非 ASCII 的 1/50 换算成同一整数单位，避免浮点边界误差。
        // Fits 和 WrapImport 必须按相同规则跳过代理对的后半部分，避免校验与切分结果不一致。
        private const int Capacity = 50 * 199;

        private static int Weight(char ch)
        {
            return ch < 128 ? 50 : 199;
        }

        internal static bool Fits(string value)
        {
            int cost = 0;
            for (int p = 0; p < value.Length; p++)
            {
                char ch = value[p];
                if (ch == '\r' || ch == '\n')
                {
                    cost = 0;
                    continue;
                }

                cost += Weight(ch);
                if (cost > Capacity)
                {
                    return false;
                }

                if (char.IsSurrogatePair(value, p))
                {
                    p++;
                }
            }

            return true;
        }

        // 只处理粘贴。原本能发的行保留原样，超长行按停顿拆开，原来的换行始终保留。
        internal static string WrapImport(string text, ref int caret)
        {
            var result = new System.Text.StringBuilder(text.Length);
            int original = caret;
            for (int line = 0; line < text.Length;)
            {
                int end = line;
                while (end < text.Length && text[end] != '\r' && text[end] != '\n')
                {
                    end++;
                }

                for (int start = line; start < end;)
                {
                    int cut = FindBreak(text, start, end, start != line);
                    if (cut == start)
                    {
                        // 单个组合序列已超出整段容量，拒绝整次粘贴，不留下半个符号。
                        caret = original;
                        return null;
                    }

                    result.Append(text, start, cut - start);
                    if (cut < end)
                    {
                        result.Append("\r\n");
                        if (cut <= original)
                        {
                            caret += 2;
                        }
                    }

                    start = cut;
                }

                line = end;
                while (line < text.Length && (text[line] == '\r' || text[line] == '\n'))
                {
                    result.Append(text[line++]);
                }
            }

            return result.ToString();
        }

        private const string Closing = "”’」』）】》〉)]\"";
        private const string Sentence = "。！？!?；;…";
        private const string Clause = "，,、：:";

        private static bool Attached(char c)
        {
            return Closing.IndexOf(c) >= 0 || Sentence.IndexOf(c) >= 0 || Clause.IndexOf(c) >= 0 || c == '.';
        }

        private static int Scalar(string text, int index)
        {
            return char.IsSurrogatePair(text, index) ? char.ConvertToUtf32(text, index) : text[index];
        }

        private static bool RegionalIndicator(int code)
        {
            return code >= 0x1F1E6 && code <= 0x1F1FF;
        }

        private static bool ExtendsSymbol(string text, int index, int code)
        {
            if ((code >= 0x1F3FB && code <= 0x1F3FF) || (code >= 0xE0020 && code <= 0xE007F) ||
                (code >= 0xE0100 && code <= 0xE01EF))
            {
                return true;
            }

            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, index);
            return category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.EnclosingMark ||
                category == UnicodeCategory.SpacingCombiningMark;
        }

        // .NET Framework 的 StringInfo 会拆开部分旗帜和零宽连接符序列。
        // 逐码点计费，整个符号能放下才推进断句位置。
        private static bool TryConsumeSymbol(string text, int end, ref int position, ref int cost)
        {
            int i = position, total = cost;
            int code = Scalar(text, i);
            bool firstFlag = RegionalIndicator(code);
            while (true)
            {
                total += Weight(text[i]);
                if (total > Capacity)
                {
                    return false;
                }

                i += code > 0xFFFF ? 2 : 1;
                if (i == end || (text[i] < 0x300 && code != 0x200D))
                {
                    break;
                }

                int next = Scalar(text, i);
                if (code != 0x200D && next != 0x200D && !(firstFlag && RegionalIndicator(next)) &&
                    !ExtendsSymbol(text, i, next))
                {
                    break;
                }

                firstFlag = false;
                code = next;
            }

            position = i;
            cost = total;
            return true;
        }

        // 目标约 22 个汉字。句末优先于逗号，逗号优先于空格，避免为几个字单独发一条。
        // 每轮最多向前看一条消息，偏移以 UTF-16 计，容量以 Unicode 码点计。
        private static int FindBreak(string text, int start, int end, bool continuation)
        {
            int p = start, cost = 0, best = 0, bestScore = int.MaxValue;
            int penalty = -1, lastSafe = 0, quoteDepth = 0;
            while (p < end)
            {
                char ch = text[p];
                if (!TryConsumeSymbol(text, end, ref p, ref cost))
                {
                    break;
                }

                if (p == end)
                {
                    break;
                }

                char next = text[p];
                if ("“‘「『".IndexOf(ch) >= 0)
                {
                    quoteDepth++;
                }
                else if (quoteDepth > 0 && "”’」』".IndexOf(ch) >= 0)
                {
                    quoteDepth--;
                }

                if (Sentence.IndexOf(ch) >= 0 || (ch == '.' && (char.IsWhiteSpace(next) || Closing.IndexOf(next) >= 0)))
                {
                    penalty = 0;
                }
                else if (Clause.IndexOf(ch) >= 0)
                {
                    // 保留 1,000 和 12:30 这类数字中的分隔符。
                    bool inNumber = p - start >= 2 && char.IsDigit(text[p - 2]) && char.IsDigit(next);
                    penalty = inNumber ? -1 : (ch == '、' ? 20 : 11);
                }
                else if (char.IsWhiteSpace(ch))
                {
                    penalty = penalty < 0 ? 16 : penalty;
                }
                else if (Closing.IndexOf(ch) < 0)
                {
                    penalty = -1;
                }

                // 一起带上句末的叹号、省略号和右引号，如「真的吗？！」。
                if (Attached(next))
                {
                    continue;
                }

                if (cost <= Capacity - 8 * 199)
                {
                    lastSafe = p;
                }

                if (penalty < 0 || end - p < 6)
                {
                    continue;
                }

                // 一句对白能装下时，宁可在冒号后分段，也尽量别从引号中间切开。
                int score = Math.Abs(cost - 22 * 199) + (penalty + (quoteDepth > 0 ? 24 : 0)) * 199;
                if (cost < 8 * 199)
                {
                    score += 16 * 199;
                }

                if (score < bestScore || (score == bestScore && char.IsWhiteSpace(ch)))
                {
                    best = p;
                    bestScore = score;
                }
            }

            if (p == end)
            {
                return continuation && cost > 30 * 199 && best != 0 ? best : end;
            }

            if (best != 0)
            {
                return best;
            }

            // 无标点的长串仍按容量切，只有下段要从标点开始时才往前让几个字。
            return lastSafe != 0 && Attached(text[p]) ? lastSafe : p;
        }

        // Only normalize when editing. Retain one empty paragraph per gap and map the caret.
        // Never treat a soft wrap as a paragraph separator.
        internal static string CleanParagraphs(string text, ref int anchor, Func<int, int, bool> keepTrailingSpace = null)
        {
            if (text.Length == 0)
            {
                return text;
            }

            var output = new System.Text.StringBuilder(text.Length);
            int original = anchor;
            bool haveRow = false, previousBlank = false;
            for (int start = 0;;)
            {
                int end = start, bodyEnd = start;
                while (end < text.Length && text[end] != '\r' && text[end] != '\n')
                {
                    if (!char.IsWhiteSpace(text[end]))
                    {
                        bodyEnd = end + 1;
                    }

                    end++;
                }

                bool blank = bodyEnd == start;
                if (blank && previousBlank)
                {
                    if (original >= start)
                    {
                        anchor = output.Length;
                    }
                }
                else
                {
                    int keep = bodyEnd;
                    // An unfinished space may become the separator in "hello world".
                    // Preserve it only at the active caret, and never on a whitespace-only wrap.
                    if (original == end && end > bodyEnd && keepTrailingSpace != null && keepTrailingSpace(end, bodyEnd))
                    {
                        keep = end;
                    }

                    if (haveRow)
                    {
                        output.Append("\r\n");
                    }

                    if (original >= start)
                    {
                        anchor = output.Length + Math.Min(original - start, keep - start);
                    }

                    output.Append(text, start, keep - start);
                    haveRow = true;
                }

                if (end == text.Length)
                {
                    break;
                }

                previousBlank = blank;
                start = end + 1;
                if (text[end] == '\r' && start < text.Length && text[start] == '\n')
                {
                    start++;
                }
            }

            return output.ToString();
        }
    }
}
