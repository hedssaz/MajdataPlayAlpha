#nullable enable
namespace MajdataPlay.Settings.OptionEnumerators
{
    /// <summary>
    /// Copies the values of a profile into the custom items. <see cref="JudgeProfileOption.Custom"/> is only shown while the
    /// items differ from all profiles; it cannot be selected.
    /// </summary>
    public sealed class JudgeValuesEnumerator : JudgeProfileEnumerator, IOptionEnumerator
    {
        public override bool MoveNext()
        {
            while (base.MoveNext())
            {
                if (Current is not JudgeProfileOption.Custom)
                {
                    return true;
                }
            }
            return false;
        }

        public override bool MovePrevious()
        {
            while (base.MovePrevious())
            {
                if (Current is not JudgeProfileOption.Custom)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
