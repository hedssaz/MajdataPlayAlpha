using MajdataPlay.Scenes.Game.Judging;
using MajdataPlay.Settings.OptionEnumerators;
using MajdataPlay.Settings.Runtime;
using Newtonsoft.Json;
#nullable enable
namespace MajdataPlay.Settings
{
    public class JudgeOptions
    {
        [OptionEnumerator(typeof(JudgeProfileEnumerator))]
        public JudgeProfileOption JudgeProfile { get; set; } = SettingDefaults.Judge.JudgeProfile;

        /// <summary>The profile whose values the custom items have. Setting it copies them.</summary>
        [JsonIgnore]
        [OptionEnumerator(typeof(JudgeValuesEnumerator))]
        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public JudgeProfileOption JudgeValues
        {
            get => JudgeProfiles.FindValues(this);
            set => JudgeProfiles.CopyValues(value, this);
        }

        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public bool SlideWindow { get; set; } = SettingDefaults.Judge.SlideWindow;

        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public bool SlideDistance { get; set; } = SettingDefaults.Judge.SlideDistance;

        [Step("1")]
        [Range("0", "4")]
        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public int SlideAreasAhead { get; set; } = SettingDefaults.Judge.SlideAreasAhead;

        [Step("0.1")]
        [Range("0", "4")]
        [DisableValues("0.1", "0.2", "0.3", "0.4", "0.5")]
        [TranslateValues("0")]
        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public float TouchCircles { get; set; } = SettingDefaults.Judge.TouchCircles;

        [Step("0.1")]
        [Range("0", "1.5")]
        [DisableValues("0.1", "0.2", "0.3", "0.4", "0.5")]
        [TranslateValues("0")]
        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public float SlideCircles { get; set; } = SettingDefaults.Judge.SlideCircles;

        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public bool SlideAnyFinger { get; set; } = SettingDefaults.Judge.SlideAnyFinger;

        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public bool KeysByDirection { get; set; } = SettingDefaults.Judge.KeysByDirection;

        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public bool SlideIntoKeys { get; set; } = SettingDefaults.Judge.SlideIntoKeys;

        [ShowInSettingUIWhen(nameof(JudgeProfile), JudgeProfileOption.Custom)]
        public bool HoldReleases { get; set; } = SettingDefaults.Judge.HoldReleases;

        [OptionEnumerator(typeof(GameOffsetEnumerator))]
        public float AudioOffset { get; set; } = SettingDefaults.Judge.AudioOffset;

        [OptionEnumerator(typeof(GameOffsetEnumerator))]
        public float JudgeOffset { get; set; } = SettingDefaults.Judge.JudgeOffset;

        [OptionEnumerator(typeof(GameOffsetEnumerator))]
        public float AnswerOffset { get; set; } = SettingDefaults.Judge.AnswerOffset;

        [OptionEnumerator(typeof(GameOffsetEnumerator))]
        public float TouchPanelOffset { get; set; } = SettingDefaults.Judge.TouchPanelOffset;

        public bool EnableJudgeTimingGauge { get; set; } = SettingDefaults.Judge.EnableJudgeTimingGauge;

        public bool AutoAdjustAudioOffset { get; set; } = SettingDefaults.Judge.AutoAdjustAudioOffset;

        public OffsetUnitOption OffsetUnit { get; set; } = SettingDefaults.Judge.OffsetUnit;

        public JudgeModeOption Mode { get; set; } = SettingDefaults.Judge.Mode;

        public bool DisplayCriticalPerfect { get; set; } = SettingDefaults.Judge.DisplayCriticalPerfect;

        public bool DisplayBreakScore { get; set; } = SettingDefaults.Judge.DisplayBreakScore;

        [UseGeneralTranslation(TranslationTarget.OptionValue)]
        public JudgeDisplayOption FastLateType { get; set; } = SettingDefaults.Judge.FastLateType;

        [UseGeneralTranslation(TranslationTarget.OptionValue)]
        public JudgeDisplayOption NoteJudgeType { get; set; } = SettingDefaults.Judge.NoteJudgeType;

        [UseGeneralTranslation(TranslationTarget.OptionValue)]
        public JudgeDisplayOption TouchJudgeType { get; set; } = SettingDefaults.Judge.TouchJudgeType;

        [UseGeneralTranslation(TranslationTarget.OptionValue)]
        public JudgeDisplayOption SlideJudgeType { get; set; } = SettingDefaults.Judge.SlideJudgeType;

        [UseGeneralTranslation(TranslationTarget.OptionValue)]
        public JudgeDisplayOption BreakJudgeType { get; set; } = SettingDefaults.Judge.BreakJudgeType;

        [UseGeneralTranslation(TranslationTarget.OptionValue)]
        public JudgeDisplayOption BreakFastLateType { get; set; } = SettingDefaults.Judge.BreakFastLateType;

        public JudgeModeOption SlideSortOrder { get; set; } = SettingDefaults.Judge.SlideSortOrder;

        [Step("0.05")]
        [Range("0", "1")]
        [TranslateValues("0")]
        public float OuterJudgeDistance { get; set; } = SettingDefaults.Judge.OuterJudgeDistance;

        [Step("0.05")]
        [Range("0", "1")]
        [TranslateValues("0")]
        public float InnerJudgeDistance { get; set; } = SettingDefaults.Judge.InnerJudgeDistance;

        public bool DisplayHoldHeadJudgeResult { get; set; } = SettingDefaults.Judge.DisplayHoldHeadJudgeResult;
    }
}
