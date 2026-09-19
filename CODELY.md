

## Codely Structured Memories

### User

### Feedback
- [2026-09-17 13:44:45] 诊断"UI 点击无效"的实证流程：①EventSystem.RaycastAll 在四个按钮中心逐个采样验证射线命中；②按钮 onClick 挂哨兵监听区分"点击未到达"与"到达但无反馈"；③屏幕画布标记 Input.mousePosition 让用户肉眼对比坐标映射（无 GraphicRaycaster 不拦截点击）。**Why:** 程序化 onClick.Invoke 只能证明处理器在线，无法证明物理鼠标管线；真实点击必须用户参与。**How to apply:** exec_runtime_script 的限时同步窗口常与用户操作错开（实测两次窗口用户均未及时操作），应改为交付异步自查步骤让用户按自己节奏验证并回报环境信息。
- [2026-09-19 16:17:43] 深色模型导入的视觉验证方法：capture_asset/截图+VLM 会把"正确法线贴图+预览强光"下的深青灰石砖模型误读成"白面+白色条纹"（2026-09-19 新房间模型曾因此被误判导入失败）。**Why:** VLM 对小尺寸深色渲染的颜色命名不可靠，预览管线光照也不可控。**How to apply:** 判定贴图/UV 是否损坏，用 Unlit/Texture 材质离屏渲染+像素统计（avgRGB/lumStd/whiteFrac）与已知良好基线对照（新旧模型统计一致即映射无损）；材质贴图赋值、UV 范围、TextureImporter 类型等数据级检查先于截图分析，截图只作最后视觉门。
- [2026-09-19 17:54:40] 相机机位标定方法论（2026-09-19 菜单运镜实测）：用户给的参考截图是 Scene 视图抓图（带编辑器 UI、FOV 未必等于游戏相机的 60），VLM 对同一图的尺寸/百分比估计常自相矛盾（门的画面占比曾给出 24%/40%/22%/88% 四种说法，多轮反馈来回打架）。**Why:** VLM 读图无尺度锚点，尺寸估计不可作为收敛目标。**How to apply:** ①从参考图只提取定性骨架（主体是哪个、哪面墙纵深、平视/俯仰、次要物体相对方位）；②用已知几何（目标包围盒+FOV）解析求机位；③渲染后与参考合成对比时，合成图必须用纯像素拷贝（GL.LoadPixelMatrix+Graphics.DrawTexture 会把半边垂直翻转，曾毒化一整轮对比结论）；④骨架一致即停，别追 VLM 百分比数字；⑤多候选机位各渲染一张让 VLM 二选一比盲调快；⑥最优路径：用户在场且愿意动手时，直接让用户手摆相机、Codely 逐个「读位姿→写标记」（5 机位两轮往返即定稿），比任何渲染迭代校准都准。


### Project
- [2026-09-17 13:23:00] Tuanjie/codely 工具链：exec_editor_script / exec_runtime_script 编译环境不引用项目 asmdef 程序集——访问项目类型需 TypeCache.GetTypesDerivedFrom<MonoBehaviour>() 按名反射 + AddComponent(Type) + SerializedObject；Tuanjie 版 ugui 的 DefaultControls.Resources 无 arrow 字段。
- [2026-09-17 13:23:00] 团结引擎脚本建 UI prefab 陷阱：Edit Mode 用脚本创建 Canvas 时 renderMode 默认是 WorldSpace 而非 ScreenSpaceOverlay——必须显式设 canvas.renderMode=RenderMode.ScreenSpaceOverlay 再存 prefab，否则运行时画布不可见（2026-09-17 主菜单曾因此全黑）。
- [2026-09-17 13:44:45] 团结引擎 Game 视图缩放诊断要点：小窗口（如 857×655pt）显示 1920×1080 时内容 ~0.45 缩放且上下黑边（ZoomableArea.shownArea 高 1420>1080）；gameMouseScale(2.2404=1/defaultScale) 与实际 m_Scale(0.45) 可能不一致。诊断 UI 点击落点异常时先反射读 GameView 的 m_ZoomArea 状态。
- [2026-09-17 15:25:18] TJGenerators 扩展通道在本项目不可用：项目路径含中文（坠塔/坠落之塔），Codely CLI 会把工作区名（文件夹 basename）强制注入 execute_custom_tool 参数，TJGenerators 将其设为 X-Workspace-Name 请求头，Unity 原生 UnityWebRequest 拒绝非 ASCII 头值 → 报 "Header value contains invalid characters"，任务无法提交且参数无法覆盖。**解法：用 MCP 生成工具（generate_image 等）走服务端通道，完全绕开此链路；MCP 调用时显式传 ASCII workspace_name（如 FallingTower）。**根治需改项目路径为 ASCII 或等官方修复。
- [2026-09-17 16:06:02] uGUI Button ColorTint 状态色与 targetGraphic.color 是相乘关系——改按钮配色必须把 targetGraphic 颜色保持白色、只改 Button.colors，否则二次相乘变黑（第一版菜单按钮 Image 与 normalColor 同设 #2B2B3D 导致按钮底几乎纯黑不可见）。
- [2026-09-17 16:06:02] uGUI prefab 陷阱两条：①"组"面板（根节点+子元素）在 prefab 里默认隐藏时，代码必须 SetActive 根节点——只激活子物体 activeSelf=True 但 activeInHierarchy=False 不渲染，验证要查 activeInHierarchy；②底部锚点 (0.5,0)+pivot (0.5,0) 时 anchoredPosition 用负 y 会把元素放到父盒外下方，盒内底部应使用正 y（退出弹窗是/否与设置关闭按钮曾因此挂出盒外）。
- [2026-09-17 18:14:55] 本机视觉取证方法：Tuanjie 编辑器 Play 模式下 Texture2D.ReadPixels 返回窗口背景灰（#C8C8C8）不可用，可靠的取证是 ScreenCapture.CaptureScreenshot(path)（抓 Game 视图缓冲，1920×1080 暗场景 PNG 约 2.7MB）；MP4 录屏超过约 5MB 会超 analyze_multimedia 大小上限，逐状态验证优先用截图而非长录屏。
- [2026-09-17 19:03:23] 本机编辑器常有第二个 AI（Tuanjie AI 面板/Cowork GLM）并行操作同一工程，用户本人也会在自动化测试期间实时操作编辑器（点按钮/缩放 Game 视图，实测曾把 Game 视图缩到 160×262 并在采样中途点击按钮造成"在途过渡"脏状态）：遇到诡异编辑器状态（Game 视图消失/黑录屏/多余物体/分辨率异常）先怀疑并行操作者；自动化验证脚本启动时应先断言干净初始态（组激活状态与位置归零）再采样。黑屏录屏已知原因=GameView 窗口实例重复（隐藏实例被抓）——修复：遍历 Resources.FindObjectsOfTypeAll(GameView) 逐个 ew.Close() 后用菜单 Window/General/Game 重建。

- [2026-09-17 19:03:23] 本机编辑器有效帧率波动大（自动化测试期间实测 ~20fps，卡顿时单帧可超 300ms）：UI 补间动画若直接按 Time.unscaledDeltaTime/duration 推进，会被单个大帧跳完、视觉上等于瞬间消失（0.3s 淡变曾因此被用户报为"直接消失"）。**所有 UI 位移/渐变动画必须钳制单帧推进量（Mathf.Min(dt, 0.05f)），每段时长建议 ≥0.5s**；验证平滑度用逐帧采样 alpha/anchoredPosition 序列。
- [2026-09-19 16:23:15] 房间模型导入链路：本机 Blender 5.2.2 实际在 D:\blender-5.2.2-windows-x64\blender.exe，注册表 blendfile 关联指向已删除的 D:\blender（失效），Tuanjie 直接导 .blend 会失败；项目约定走 FBX+.fbm 模式（Assets/_Project/Art/）。可靠流程：blender -b <blend> --python 脚本，先把 img.packed_file.data 原字节解包到临时 textures/ 并重设 img.filepath（打包贴图不先解包则 FBX path_mode='COPY' 找不到源文件、.fbm 为空），再 bpy.ops.export_scene.fbx(path_mode='COPY', add_leaf_bones=False, object_types={'MESH','EMPTY'})。**Blender 5.2.2 FBX 导出器默认会把场景相机和灯光一并导出（必须显式传 object_types 排除）**，否则模型进 Unity 后自带 depth=0 Skybox 相机劫持 Game View 画面、附带 intensity=1000 的 Blender 默认灯导致严重过曝（2026-09-19 修复：重导 FBX 原路径覆盖保 GUID，场景实例自动更新）。Blender FBX 导出器不导复合 metallic-roughness 贴图（5 张 MR 图不随 FBX，与旧版一致）；FBX 网格 uv0+uv2 跳过 uv1，脚本访问 UV 会刷 "shaderChannelIndex out of range" 断言，已知无害。另：旧 PrisonRoom.fbm 的 *_normal.png 被按彩色贴图导入（type=Default，法线错误渲染有杂点），新 475k 版已正确识别为 NormalMap。
- [2026-09-19 18:17:15] 主菜单运镜系统布局（2026-09-19 用户手摆定稿）：MenuCameraTour.cs 挂在 BootSceneRoot/Camera（表现层、追加 onClick、代码冻结），机位标记在 BootSceneRoot/MenuCameraRig/View_*，由作者在编辑器手摆相机、Codely 用「读当前相机位姿→写入标记」流程录入。按钮映射：初始 View_Overview(-0.34,0.80,1.16)/euler(7.4,248.7,1.3)、开始游戏→View_Door(-1.12,0.58,1.19)、图鉴→View_Desk(-1.57,0.84,0.60，带23°roll)、设置→View_Candle(-1.55,0.84,0.88)、退出游戏→View_Bed(-1.00,0.62,0.81)；成就不运镜（_achievementsView 置空，MoveTo 有空保护）。图鉴/成就无子面板仅弹 Toast「开发中」，相机停原位直到点其他按钮。退出流程（2026-09-19）已改设置式：MenuExitSubMenu.cs 挂 MainMenuPanel、Start 后注册监听压掉 MainMenuPanel.OnExitClicked 的 ExitModal SetActive(true)（同帧无闪烁），滑入 ExitSubMenuGroup（确认退出→Application.Quit / 返回→回主菜单，BootSceneRoot.prefab 内复制自 SettingsSubMenuGroup 的 340×56 按钮模式）；MenuCameraTour._exitNoButton 已改接 ExitBackButton；ExitModal 物体保留但不再显示。音量调节（2026-09-19 二次迭代定稿）：MenuSettingsSubMenu 点"音量调节"→滑块自该行右侧滑出（文字保留，prefab 内 VolumeButton/VolumeSlider 220×20 停靠位 (296,0) 相对按钮中心，行右缘外 16px，复制自旧 SettingsPanel 滑条风格），动画与文字组过渡同款（smoothstep+位移+渐变+钳制单帧推进量，0.5s/300px 参数复用 _groupSlide*）；再点滑回，返回时随行滑回；拖动实时调 AudioListener.volume 并 PlayerPrefs("MasterVolume") 持久化，Awake 恢复。滑块 GO 上有 CanvasGroup 控制渐变与交互。首次方案是"文字原地替换滑块"，用户否决改为右侧滑出。View_Window 标记闲置保留；View_Lamp 已改名 View_Candle。房间北墙是实心墙，门外看不到门。全部为场景实例覆盖，用户保存 Boot.scene 后生效；_moveDuration=1.2s 可调。





### Reference

