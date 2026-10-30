using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FallTower.Net.Editor
{
    // M0 联机验证工具（2026-10-30）：只打 Boot 场景的开发构建，作为同机第二个联机实例。
    // 同一工程不能开两个编辑器（项目锁），编辑器当主机 + 本构建当客户端是同机验证的最短路径。
    // 输出在项目根 Builds/LanTest/（.gitignore 已排除 /Builds/），正式整包构建仍走正常发布流程。
    public static class LanBuildVerifier
    {
        [MenuItem("FallTower/构建联机验证包（仅Boot场景）")]
        public static void BuildLanTest()
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Boot.scene", "Assets/Scenes/Game.scene" }, // Boot(离线)+Game(F1 联机 onlineScene)
                locationPathName = "Builds/LanTest/FallingTower-LanTest.exe",
                target = BuildTarget.StandaloneWindows64, // 显式指定：本工程活动构建目标无效（platform 0 实测）
                options = BuildOptions.Development | BuildOptions.AllowDebugging
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[LAN] 构建结果：" + report.summary.result + " → " + report.summary.outputPath);
        }
    }
}
