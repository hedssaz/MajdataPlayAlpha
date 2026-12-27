using Cysharp.Threading.Tasks;
using MajdataPlay.Diagnostics;
using MajdataPlay.IO;
using MajdataPlay.Utils;
using UnityEngine;
#nullable enable
namespace MajdataPlay.Scenes.Game
{
    // Loading must not leave the player in front of a frozen screen.
    public partial class GamePlayManager
    {
        readonly LoadingWatch _loading = new();

        /// <summary>Returns to the song list when a step of loading stands still.</summary>
        void WatchLoading()
        {
            if (State != GamePlayStatus.Loading || !GameManager.IsAppOnFocus || !_loading.IsStuck(Time.unscaledDeltaTime))
            {
                return;
            }
            MajDebug.LogError("Loading", $"No progress in the step \"{_loading.Step}\", returning to the song list");
            _loading.Begin(null);
            GiveUpLoading().Forget();
        }

        async UniTaskVoid GiveUpLoading()
        {
            State = GamePlayStatus.Ended;
            _cts.Cancel();
            InputManager.ClearAllSubscriber();
            _sceneSwitcher.SetLoadingText("MAJTEXT_ERR_LOAD_CHART_FAILED".i18n(), Color.red);
            await UniTask.Delay(1500, true);
            ReturnTo().Forget();
        }
    }
}
