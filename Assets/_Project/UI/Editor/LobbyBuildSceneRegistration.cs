using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FallTower.UI.Editor
{
    // Lobby 场景构建登记：人物选择界面由 LobbyBootstrap 按场景名加载，场景文件不被任何已提交
    // 场景/预制体引用，极易在换机器、重排构建列表后漏登记——漏了 Play 时 LoadScene 会直接报
    // "not included in build settings"。本登记器在每次域重载后幂等补登记，让构建列表自愈。
    [InitializeOnLoad]
    internal static class LobbyBuildSceneRegistration
    {
        private const string LobbyScenePath = "Assets/Scenes/Lobby.scene";

        static LobbyBuildSceneRegistration()
        {
            EnsureRegistered();
        }

        private static void EnsureRegistered()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == LobbyScenePath) return;
            }
            scenes.Add(new EditorBuildSettingsScene(LobbyScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[Lobby] 已把 " + LobbyScenePath + " 登记进构建场景列表");
        }
    }
}
