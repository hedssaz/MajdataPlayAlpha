using MajdataPlay.Scenes.Game;
using MajdataPlay.Settings;
using MajdataPlay.i18n;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace MajdataPlay.Scenes.List
{
    public class MaiScoreDisplayer : MonoBehaviour
    {
        [SerializeField]
        [FormerlySerializedAs("archieveRate")]
        TextMeshProUGUI _archieveRate;

        [SerializeField]
        [FormerlySerializedAs("apbg")]
        GameObject _APbg;

        [SerializeField]
        [FormerlySerializedAs("clearMark")]
        TextMeshProUGUI _clearMark;

        [SerializeField]
        [FormerlySerializedAs("rank")]
        TextMeshProUGUI _rank;

        public void SetScore(ISongDetail songDetail, ChartLevel level)
        {
            var scores = ScoreManager.GetProfileScores(songDetail, level);
            var score = scores.Main.Score;
            if (score.PlayCount == 0)
            {
                _APbg.SetActive(false);
                _archieveRate.enabled = false;
                _rank.text = "";
            }
            else
            {
                var isClassic = MajInstances.GameManager.UserSettings.Judge.Mode == JudgeModeOption.Classic;
                _archieveRate.text = Format(score, isClassic);
                _archieveRate.enabled = true;
                _APbg.SetActive(false);
                if (score.ComboState == ComboState.APPlus)
                {
                    _APbg.SetActive(true);
                    _clearMark.text = "AP+";
                }
                else if (score.ComboState == ComboState.AP)
                {
                    _APbg.SetActive(true);
                    _clearMark.text = "AP";
                }
                else if (score.ComboState == ComboState.FCPlus)
                {
                    _APbg.SetActive(true);
                    _clearMark.text = "FC+";
                }
                else if (score.ComboState == ComboState.FC)
                {
                    _APbg.SetActive(true);
                    _clearMark.text = "FC";
                }
                var dxacc = score.Acc.DX;
                var rank = _rank;
                if (dxacc >= 100.5f)
                {
                    rank.text = "SSS+";
                }
                else if (dxacc >= 100f)
                {
                    rank.text = "SSS";
                }
                else if (dxacc >= 99.5f)
                {
                    rank.text = "SS+";
                }
                else if (dxacc >= 99f)
                {
                    rank.text = "SS";
                }
                else if (dxacc >= 98f)
                {
                    rank.text = "S+";
                }
                else if (dxacc >= 97f)
                {
                    rank.text = "S";
                }
                else
                {
                    _rank.text = "";
                }
            }
            ShowProfiles(scores);
        }

        // Relative to the big score, in the space between it and the button to the next song.
        const float TagHeight = 46f;
        const float TagX = 132f;
        const float TagXWithoutMark = 54f;
        const float OthersX = 126f;
        const float OthersY = 22f;
        const float LineWidth = 112f;
        const float LineHeight = 26f;

        TextMeshProUGUI _tag;
        TextMeshProUGUI _others;

        /// <summary>Names the judge profile of the big score, unless it is the normal one, and lists the other scores.</summary>
        void ShowProfiles(in ProfileScores scores)
        {
            if (!scores.IsMainNamed && scores.Others.Count == 0)
            {
                if (_tag != null)
                {
                    _tag.enabled = false;
                    _others.enabled = false;
                }
                return;
            }
            if (_tag == null)
            {
                _tag = CreateText("Profile", 24f);
                _others = CreateText("OtherProfiles", 17f);
            }
            _tag.text = NameOf(scores.Main.Profile);
            var isMarked = _APbg.activeSelf;
            Place(_tag, new Vector2(isMarked ? TagX : TagXWithoutMark, TagHeight), new Vector2(LineWidth, 36f), new Vector2(0f, .5f));
            _tag.enabled = scores.IsMainNamed;

            var isClassic = MajInstances.GameManager.UserSettings.Judge.Mode == JudgeModeOption.Classic;
            var builder = new StringBuilder();
            foreach (var other in scores.Others)
            {
                if (builder.Length > 0)
                {
                    builder.Append('\n');
                }
                builder.Append(NameOf(other.Profile)).Append(' ').Append(Format(other.Score, isClassic));
            }
            _others.text = builder.ToString();
            Place(_others, new Vector2(OthersX, OthersY), new Vector2(LineWidth, LineHeight * Math.Max(1, scores.Others.Count)), new Vector2(0f, 1f));
            _others.enabled = scores.Others.Count > 0;
        }

        static string NameOf(JudgeProfileOption profile) =>
            (profile == JudgeProfileOption.Arcade ? "MAJTEXT_SCORE_NORMAL" : $"MAJSETTING_PROPERTY_JudgeProfile_OPTION_{profile}").i18n();

        /// <summary>Gets the text of a score. A star marks the best score of paused plays.</summary>
        static string Format(MaiScore score, bool isClassic) =>
            (isClassic ? $"{score.Acc.Classic:F2}%" : $"{score.Acc.DX:F4}%") + ((score.Assists & PlayAssists.Paused) != 0 ? "*" : string.Empty);

        TextMeshProUGUI CreateText(string objectName, float size)
        {
            var text = Instantiate(_archieveRate, _archieveRate.transform.parent);
            text.name = objectName;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .6f;
            text.fontSizeMax = size;
            text.enableWordWrapping = false;
            text.lineSpacing = -22f;
            text.alignment = TextAlignmentOptions.TopLeft;
            return text;
        }

        void Place(TextMeshProUGUI text, Vector2 offset, Vector2 size, Vector2 pivot)
        {
            var rect = text.rectTransform;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = _archieveRate.rectTransform.anchoredPosition + offset;
        }
    }
}
