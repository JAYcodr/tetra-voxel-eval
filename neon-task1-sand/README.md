# neon-task1-sand — 四面体沙子与重力规则（Unity 6 原生 C#）

## 工程概况
- **Unity 版本**：Unity 6 (`6000.7.1f1`)，原生 C#，无第三方依赖
- **验证场景**：`Assets/Scenes/TetraSandVerification.unity`
- **导出包**：`TetraSand_Task1.unitypackage`
- **截图目录**：`Screenshots/`（5 张 1280×720 实机渲染截图）
- **测试报告**：`TestResults/`（连续两轮 EditMode + PlayMode NUnit XML 与完整日志）

## 四面体几何与重力碰撞规则
- 单位格仅用于索引，每件独立占用键为 `TetraKey(Vector3Int Cell, int TetraIndex)`（`TetraIndex ∈ [0, 5]`），严禁以整格作为占用单位。
- 角点编码：`c = x + 2y + 4z`（`x, y, z ∈ {0, 1}`），Unity Y 轴向上。
- 六个等体积（`1/6`）非正四面体：
  - `T0 (0,1,3,7)`、`T1 (0,1,5,7)`、`T2 (0,2,3,7)` — 位于 `x > z` 半柱，从下到上堆叠顺序 `T1 → T0 → T2`
  - `T3 (0,4,6,7)`、`T4 (0,4,5,7)`、`T5 (0,2,6,7)` — 位于 `z > x` 半柱，从下到上堆叠顺序 `T4 → T3 → T5`
- 每次固定步判断四面体沿 `-Y` 移动 1 格时的**精确三维扫掠体积**（每件仅检测与其扫掠内部相交的 3 个四面体，不按整格判空，两个半柱互不误阻挡）；下落保留原 `TetraIndex` 与形状。
- 多件沙子采用严格全序 `(Cell.y, VerticalRank, Cell.x, Cell.z, TetraIndex)` 自底向上更新，保证 100% 确定性顺序、不穿透岩石、不重复生成、不丢失材料。

## 源码清单
- `Assets/Scripts/Core/VoxelMaterial.cs` — `Empty / Rock / Sand` 材料定义
- `Assets/Scripts/Core/TetraKey.cs` — `(Cell, TetraIndex)` 独立键与确定性自底向上比较器
- `Assets/Scripts/Core/TetraGeometry.cs` — 角点表、6 四面体顶点表、外法线面表、扫掠碰撞表与 3D 几何验证 Oracle
- `Assets/Scripts/Core/TetraWorld.cs` — 稀疏四面体世界与固定步沙子模拟
- `Assets/Scripts/Core/TetraWorldSerializer.cs` — 确定性 JSON 存档与重载
- `Assets/Scripts/Runtime/TetraMeshBuilder.cs` — 四面体分面网格与单位格参考线框构建
- `Assets/Scripts/Runtime/TetraSandDemoController.cs` — 5 工位可视化验证控制器（支持键盘单步/播放/拆支撑/存取档）
- `Assets/Shaders/TetraVertexLit.shader` — 顶点色光照着色器
- `Assets/Editor/VerificationTools.cs` — 场景生成、实机截图与 `.unitypackage` 导出工具
- `Assets/Tests/EditMode/TetraSandEditModeTests.cs` — 10 项 EditMode 自动化测试
- `Assets/Tests/PlayMode/TetraSandPlayModeTests.cs` — 1 项 PlayMode 可视化运行场景集成测试

## 自动化测试结果（连续两轮）
| 轮次 | 平台 | 通过 / 总数 | 失败 | 跳过 | 报告文件 |
| --- | --- | --- | --- | --- | --- |
| Round 1 | EditMode | 10 / 10 | 0 | 0 | `TestResults/round1-editmode.xml` |
| Round 1 | PlayMode | 1 / 1 | 0 | 0 | `TestResults/round1-playmode.xml` |
| Round 2 | EditMode | 10 / 10 | 0 | 0 | `TestResults/round2-editmode.xml` |
| Round 2 | PlayMode | 1 / 1 | 0 | 0 | `TestResults/round2-playmode.xml` |
