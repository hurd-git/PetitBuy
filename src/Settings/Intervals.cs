using System;

namespace PetitBuy
{
    internal sealed class Intervals
    {
        public const int MinMessage = 1500, MaxMessage = 7000;
        public static readonly Intervals Defaults = new Intervals(3000);
        public readonly int Message;

        public Intervals(int message)
        {
            Message = Math.Max(MinMessage, Math.Min(MaxMessage, message));
        }
    }
}
