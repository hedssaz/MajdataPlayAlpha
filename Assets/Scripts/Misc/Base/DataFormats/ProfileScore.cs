using System;
using System.Collections.Generic;
using MajdataPlay.Settings;

#nullable enable
namespace MajdataPlay
{
    /// <summary>A score with the judge profile that it was made with.</summary>
    internal readonly struct ProfileScore
    {
        public JudgeProfileOption Profile { get; init; }
        public MaiScore Score { get; init; }
    }

    /// <summary>The scores of one difficulty in all judge profiles, as they are shown to the player.</summary>
    internal readonly struct ProfileScores
    {
        /// <summary>
        /// Gets the score of the selected profile. When it has none, this is the best one of the others, so that a change of
        /// the profile never hides a score.
        /// </summary>
        public ProfileScore Main { get; init; }

        /// <summary>Gets the profiles with a score except that of <see cref="Main"/>.</summary>
        public IReadOnlyList<ProfileScore> Others { get; init; }

        /// <summary>Gets whether the profile must be named. Players who only use the arcade profile never see one.</summary>
        public bool HasTags { get; init; }

        /// <summary>Selects what is shown.</summary>
        /// <param name="scores">The profiles that have a score.</param>
        /// <param name="selected">The selected profile.</param>
        /// <param name="isClassic">Whether the classic achievements are shown.</param>
        /// <param name="empty">The score to show when there is none.</param>
        public static ProfileScores Create(List<ProfileScore> scores, JudgeProfileOption selected, bool isClassic, MaiScore empty)
        {
            if (scores.Count == 0)
            {
                return new ProfileScores
                {
                    Main = new ProfileScore { Profile = selected, Score = empty }, Others = Array.Empty<ProfileScore>()
                };
            }
            var index = scores.FindIndex(x => x.Profile == selected);
            if (index < 0)
            {
                index = 0;
                for (var i = 1; i < scores.Count; i++)
                {
                    if (AchievementOf(scores[i]) > AchievementOf(scores[index]))
                    {
                        index = i;
                    }
                }
            }
            var main = scores[index];
            scores.RemoveAt(index);
            return new ProfileScores
            {
                Main = main,
                Others = scores,
                HasTags = scores.Count > 0 || main.Profile != JudgeProfileOption.Arcade || selected != JudgeProfileOption.Arcade
            };

            double AchievementOf(ProfileScore x) => isClassic ? x.Score.Acc.Classic : x.Score.Acc.DX;
        }
    }
}
