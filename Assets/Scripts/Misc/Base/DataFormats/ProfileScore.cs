using System;
using System.Collections.Generic;
using MajdataPlay.Settings;

#nullable enable
namespace MajdataPlay
{
    /// <summary>
    /// A score with its judge profile. The arcade profile stands for the normal score, which also has the plays with larger
    /// touch areas.
    /// </summary>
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

        /// <summary>Gets the other scores. A profile is here a second time when its best paused play is better than the others.</summary>
        public IReadOnlyList<ProfileScore> Others { get; init; }

        /// <summary>Gets whether <see cref="Main"/> must be named. The normal score only is when another profile is selected.</summary>
        public bool IsMainNamed { get; init; }

        /// <summary>Selects what is shown.</summary>
        /// <param name="scores">The scores of the profiles. A better paused play comes right after the other score of its profile.</param>
        /// <param name="selected">The selected profile, which is the arcade for all that count for the normal score.</param>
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
                    if (scores[i].Profile != scores[i - 1].Profile &&
                        AchievementOf(scores[i].Score, isClassic) > AchievementOf(scores[index].Score, isClassic))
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
                IsMainNamed = main.Profile != JudgeProfileOption.Arcade || selected != JudgeProfileOption.Arcade
            };
        }

        /// <summary>Gets the achievement that the player sees.</summary>
        internal static double AchievementOf(MaiScore score, bool isClassic) => isClassic ? score.Acc.Classic : score.Acc.DX;
    }
}
