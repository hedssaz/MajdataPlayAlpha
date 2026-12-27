using MajdataPlay.IO;
using MajdataPlay.Utils;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MajdataPlay.i18n
{
    public class LocalizeTMP : MonoBehaviour
    {
        public string local_key;
        /// <summary>The key used instead on phones and tablets, or empty to use <see cref="local_key"/> there too.</summary>
        public string mobile_key;
        /// <summary>The key used instead while the picture stands alone in a wide screen, or empty.</summary>
        public string landscape_key;
        bool _isLandscape;
        TMP_Text text;
        Text text_legacy;
        // Start is called before the first frame update
        void Start()
        {
            UpdateText();
        }

        void Update()
        {
            if (string.IsNullOrEmpty(landscape_key))
            {
                enabled = false;
            }
            else if (_isLandscape != InputManager.HasSideSpace)
            {
                UpdateText();
            }
        }

        void UpdateText()
        {
            _isLandscape = InputManager.HasSideSpace;
            var key = _isLandscape && !string.IsNullOrEmpty(landscape_key) ? landscape_key
                : Application.isMobilePlatform && !string.IsNullOrEmpty(mobile_key) ? mobile_key : local_key;
            try
            {
                text = GetComponent<TMP_Text>();
                text.text = key.i18n();
            }
            catch { }
            try
            {
                text_legacy = GetComponent<Text>();
                text_legacy.text = key.i18n();
            }
            catch { }
        }

    }
}