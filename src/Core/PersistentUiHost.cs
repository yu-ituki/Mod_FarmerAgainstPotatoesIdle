using System;
using UnityEngine;

namespace FAPI_QoLMod.Core
{
    /// <summary>
    /// BepInEx.cfg の HideManagerGameObject 設定に依存せず、
    /// シーン遷移で破棄されない専用の Update / OnGUI ホストコンポーネント。
    /// 他の Unity (Mono) + BepInEx 5 Mod にもそのまま再利用可能。
    /// </summary>
    public sealed class PersistentUiHost : MonoBehaviour
    {
        public event Action OnTick;
        public event Action OnDrawGui;

        public static PersistentUiHost Create(string objectName)
        {
            var go = new GameObject(objectName);
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            return go.AddComponent<PersistentUiHost>();
        }

        private void Update()
        {
            OnTick?.Invoke();
        }

        private void OnGUI()
        {
            OnDrawGui?.Invoke();
        }
    }
}
