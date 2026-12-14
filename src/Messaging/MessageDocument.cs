using System.Collections.Generic;

namespace PetitBuy
{
    // Messages 与 Offsets 按发送序号一一对应。空段只留在原文里，软折行不参与分段。
    // 偏移按原文的 UTF-16 单元记录，与 Win32 EDIT 一致。按内容反查会误定位重复段落。
    internal sealed class MessageDocument
    {
        public readonly string Text;
        public readonly string[] Messages;
        public readonly int[] Offsets;

        public MessageDocument(string text)
        {
            Text = text;
            var messages = new List<string>();
            var offsets = new List<int>();
            for (int start = 0; start < text.Length;)
            {
                int end = start;
                int last = start;
                while (end < text.Length && text[end] != '\r' && text[end] != '\n')
                {
                    if (!char.IsWhiteSpace(text[end]))
                    {
                        last = end + 1;
                    }

                    end++;
                }

                if (last > start)
                {
                    offsets.Add(start);
                    messages.Add(text.Substring(start, last - start));
                }

                start = end + 1;
                if (start < text.Length && text[end] == '\r' && text[start] == '\n')
                {
                    start++;
                }
            }

            Messages = messages.ToArray();
            Offsets = offsets.ToArray();
        }
    }
}
