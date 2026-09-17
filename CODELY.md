

## Codely Structured Memories

### User

### Feedback
- [2026-09-17 13:44:45] 诊断"UI 点击无效"的实证流程：①EventSystem.RaycastAll 在四个按钮中心逐个采样验证射线命中；②按钮 onClick 挂哨兵监听区分"点击未到达"与"到达但无反馈"；③屏幕画布标记 Input.mousePosition 让用户肉眼对比坐标映射（无 GraphicRaycaster 不拦截点击）。**Why:** 程序化 onClick.Invoke 只能证明处理器在线，无法证明物理鼠标管线；真实点击必须用户参与。**How to apply:** exec_runtime_script 的限时同步窗口常与用户操作错开（实测两次窗口用户均未及时操作），应改为交付异步自查步骤让用户按自己节奏验证并回报环境信息。

### Project
- [2026-09-17 13:23:00] Tuanjie/codely 工具链：exec_editor_script / exec_runtime_script 编译环境不引用项目 asmdef 程序集——访问项目类型需 TypeCache.GetTypesDerivedFrom<MonoBehaviour>() 按名反射 + AddComponent(Type) + SerializedObject；Tuanjie 版 ugui 的 DefaultControls.Resources 无 arrow 字段。
- [2026-09-17 13:23:00] 团结引擎脚本建 UI prefab 陷阱：Edit Mode 用脚本创建 Canvas 时 renderMode 默认是 WorldSpace 而非 ScreenSpaceOverlay——必须显式设 canvas.renderMode=RenderMode.ScreenSpaceOverlay 再存 prefab，否则运行时画布不可见（2026-09-17 主菜单曾因此全黑）。
- [2026-09-17 13:44:45] 团结引擎 Game 视图缩放诊断要点：小窗口（如 857×655pt）显示 1920×1080 时内容 ~0.45 缩放且上下黑边（ZoomableArea.shownArea 高 1420>1080）；gameMouseScale(2.2404=1/defaultScale) 与实际 m_Scale(0.45) 可能不一致。诊断 UI 点击落点异常时先反射读 GameView 的 m_ZoomArea 状态。

### Reference

