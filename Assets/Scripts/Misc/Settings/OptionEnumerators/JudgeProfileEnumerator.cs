#nullable enable
namespace MajdataPlay.Settings.OptionEnumerators
{
    /// <summary>Lists the judge profiles from strict to easy.</summary>
    public class JudgeProfileEnumerator : DefaultEnumEnumerator, IOptionEnumerator
    {
        private protected override object[] GetValues() => new object[]
        {
            JudgeProfileOption.Arcade, JudgeProfileOption.TouchScreen, JudgeProfileOption.Mobile, JudgeProfileOption.Custom
        };
    }
}
