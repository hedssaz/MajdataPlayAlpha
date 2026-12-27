#nullable enable
namespace MajdataPlay.Settings
{
    public static partial class SettingDefaults
    {
        public static class Judge
        {
            /// <summary>New installations on phones and tablets start with <see cref="JudgeProfileOption.TouchScreen"/>.</summary>
            public const JudgeProfileOption JudgeProfile = JudgeProfileOption.Arcade;

            // The custom profile starts with the values of the mobile one, see JudgeProfiles.
            public const bool SlideWindow = true;

            public const bool SlideDistance = true;

            public const int SlideAreasAhead = 1;

            public const float TouchCircles = 1f;

            public const float SlideCircles = 1f;

            public const bool SlideAnyFinger = true;

            public const bool KeysByDirection = true;

            public const bool SlideIntoKeys = true;

            public const bool HoldReleases = true;

            public const float AudioOffset = 0f;

            public const float JudgeOffset = 0f;

            public const float AnswerOffset = 0f;

            public const float TouchPanelOffset = 0f;

            public const bool EnableJudgeTimingGauge = false;

        /// <summary>Measures the chart offset on load and stores it in the chart settings.</summary>
        public const bool AutoAdjustAudioOffset = true;

            public const OffsetUnitOption OffsetUnit = OffsetUnitOption.Frame;

            public const JudgeModeOption Mode = JudgeModeOption.Modern;

            public const bool DisplayCriticalPerfect = false;

            public const bool DisplayBreakScore = true;

            public const JudgeDisplayOption FastLateType = JudgeDisplayOption.Disable;

            public const JudgeDisplayOption NoteJudgeType = JudgeDisplayOption.All;

            public const JudgeDisplayOption TouchJudgeType = JudgeDisplayOption.All;

            public const JudgeDisplayOption SlideJudgeType = JudgeDisplayOption.All;

            public const JudgeDisplayOption BreakJudgeType = JudgeDisplayOption.All;

            public const JudgeDisplayOption BreakFastLateType = JudgeDisplayOption.Disable;

            public const JudgeModeOption SlideSortOrder = JudgeModeOption.Modern;

            public const float OuterJudgeDistance = 1f;

            public const float InnerJudgeDistance = 1f;

            public const bool DisplayHoldHeadJudgeResult = false;
        }
    }
}
