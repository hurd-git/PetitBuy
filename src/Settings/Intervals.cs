using System;

namespace PetitBuy
{
    internal sealed class Intervals
    {
        public const int MinMessage = 1000, MaxMessage = 9000, MinEnter = 100;
        public static readonly Intervals Defaults = new Intervals(2000, 500);
        public readonly int Message, Enter;
        public int MaxEnter
        {
            get
            {
                return Message / 2;
            }
        }

        public Intervals(int message, int enter)
        {
            Message = Math.Max(MinMessage, Math.Min(MaxMessage, message));
            Enter = Math.Max(MinEnter, Math.Min(MaxEnter, enter));
        }

        public Intervals With(bool message, int value)
        {
            return message ? new Intervals(value, Enter) : new Intervals(Message, value);
        }
    }
}
