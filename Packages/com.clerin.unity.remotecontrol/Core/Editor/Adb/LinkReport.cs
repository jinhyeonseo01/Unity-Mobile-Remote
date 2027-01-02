namespace Clerin.UnityRemote
{
    /// <summary>How good the way to the phone is, and whether that is enough for the chosen video.</summary>
    sealed class LinkReport
    {
        /// <summary>The video's bitrate changes; with less room than this it would drop often.</summary>
        const float k_Room = 1.5f;

        public bool IsWireless;
        /// <summary>What the link carries, and what the chosen video needs at most, in megabits per second.</summary>
        public float Megabits, VideoMegabits;
        /// <summary>How long the phone took to answer, in milliseconds.</summary>
        public float TypicalMs, LongestMs;
        /// <summary>How often nothing got through for a moment.</summary>
        public int Stalls;

        public bool IsFast => Megabits >= VideoMegabits * k_Room;
        public bool IsGood => IsFast && Stalls == 0;

        public string Numbers => $"{Megabits:0} Mbps  ·  answers in {TypicalMs:0.#} ms, at most {LongestMs:0} ms  ·  " +
            (Stalls == 0 ? "no stalls" : Stalls == 1 ? "1 stall" : $"{Stalls} stalls");

        public string Verdict =>
            !IsFast ? $"Too slow for the chosen video, which needs up to {VideoMegabits:0} Mbps. Choose a smaller one, or " +
                (IsWireless ? "use the cable." : "try another cable or USB port.") :
            Stalls > 0 ? "Fast enough, but it stood still for a moment. The picture stutters when that happens. " +
                (IsWireless ? "A cable does not have this problem." : "Try another cable or USB port.") :
            "Good for the chosen video.";
    }
}
