using System;

#nullable enable
namespace MajdataPlay.Scenes.Game
{
    /// <summary>Finds music that should play but stands still, for example because the system took the audio output away.</summary>
    internal struct MusicWatch
    {
        const float LIMIT_SEC = 1;
        /// <summary>The longest frame that counts. A stall of the whole game says nothing about the music.</summary>
        const float FRAME_LIMIT_SEC = 0.1f;

        double _position;
        float _waitedSec;

        /// <summary>Checks a frame.</summary>
        /// <param name="position">The position of the music in seconds, or null when it should not play now.</param>
        /// <param name="deltaSec">The real time since the last frame in seconds.</param>
        /// <returns>Whether the music has to be started again. The next answer needs the full time again.</returns>
        public bool IsStuck(double? position, float deltaSec)
        {
            if (position is not { } value || value != _position)
            {
                _position = position ?? double.NaN;
                _waitedSec = 0;
                return false;
            }
            _waitedSec += Math.Min(deltaSec, FRAME_LIMIT_SEC);
            if (_waitedSec < LIMIT_SEC)
            {
                return false;
            }
            _waitedSec = 0;
            return true;
        }
    }
}
