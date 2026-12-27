#nullable enable
namespace MajdataPlay.Diagnostics
{
    /// <summary>Writes the messages of PlayerLoopGuard.mm to the log. They come on the main thread, also between frames.</summary>
    internal static class PlayerLoopLog
    {
#if UNITY_IOS && !UNITY_EDITOR
        delegate void LogCallback(string message);

        static readonly LogCallback _write = Write;

        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void MajSetPlayerLoopLog(LogCallback callback);

        [AOT.MonoPInvokeCallback(typeof(LogCallback))]
        static void Write(string message) => MajDebug.LogWarning("App", message);

        public static void Init() => MajSetPlayerLoopLog(_write);
#else
        public static void Init() { }
#endif
    }
}
