# helium-task2-water — 四面体水域与河岸规则（Unity 6 / 原生 C#）

独立 Unity 6 (`6000.7.1f1`) 测试工程，验证基于 **6 等体积 Kuhn 四面体** 的静态水域、河床、河岸分表占用、无重叠约束、混合格浅岸/深水行走规则、单四面体移除局部边界更新与 JSON 存档一致性。

## 底层几何规则
- 单位网格坐标 `(gx, gy, gz)` 仅用于索引，最小占用单位为 **`TetCoord(Cell, TetIndex)`**（禁止整格占用）。
- Unity **Y 轴向上**，角点编号 `index = x + 2*y + 4*z` (`x, y, z ∈ {0, 1}`)：
  - `T0: (0, 1, 3, 7)`
  - `T1: (0, 1, 5, 7)`
  - `T2: (0, 2, 3, 7)`
  - `T3: (0, 4, 6, 7)`
  - `T4: (0, 4, 5, 7)`
  - `T5: (0, 2, 6, 7)`
- 24 个面（每四面体 4 面）的外法线与内/外邻接关系在 `TetCellDef` 静态构造函数中由精确顶点集合推导，并经单元测试断言完全对称且共面。

## 目录结构
- `Assets/Scripts/Core/`
  - `TetCoord.cs` — `(Cell, TetIndex)` 值类型寻址
  - `TetCellDef.cs` — 6 四面体几何、24 面邻接、点包含与竖直列求交
  - `TetTypes.cs` — 分层属性结构、行走规则、校验与边界记录
  - `TetWorldData.cs` — 水/河床/河岸/实体分表字典、零重叠约束、四面体面邻接连通河道分析、精确列采样
  - `TetWorldSaveSystem.cs` — 确定性 JSON 存档与恢复
- `Assets/Scripts/World/`
  - `TetChunkView.cs` — 分 Chunk (`4×4×4`) 平面着色网格、独立 `MeshCollider`、边界线框与暴露面记录
  - `TetWorldController.cs` — 演示河道生成、单四面体移除局部重建、存档/读档接口
- `Assets/Scripts/Player/`
  - `TetPlayerController.cs` — 基于 `MeshCollider` 物理射线接地与四面体水深规则的移动控制器
- `Assets/Scripts/Demo/`
  - `TetDemoBootstrap.cs` — 演示场景初始化、目标四面体红框标注、HUD 与快捷键
- `Assets/Shaders/` — 轻量 Built-in 顶点色着色器（陆地/河床/河岸、半透明水体、胶囊体）
- `Assets/Editor/TetProjectBuilder.cs` — 生成 `Assets/Scenes/RiverDemo.unity`、运行场景验证与截图、导出 `.unitypackage`
- `Assets/Tests/EditMode/TetCoreEditModeTests.cs` — 7 项 EditMode 单元测试
- `Assets/Tests/PlayMode/TetRiverPlayModeTests.cs` — 4 项 PlayMode 运行时物理与场景测试
- `Assets/Scenes/RiverDemo.unity` — 独立演示场景
- `Deliverables/HeliumTask2Water.unitypackage` — 导出包
- `TestResults/Round0_BugCaught/` — 首次发现并修复玩家自碰撞射线遮挡缺陷的原始记录
- `TestResults/Round1/`、`TestResults/Round2/` — 两轮完整 EditMode/PlayMode XML 结果、场景验证报告与 6 张实机截图

## 操作按键（打开 `RiverDemo.unity` 运行）
- `WASD` / 方向键：移动（陆地橙色、浅岸青绿色、深水/岩石阻挡红色）
- `R`：移除东岸目标四面体 `(8,1,5:T0)` 并触发局部边界更新
- `K` / `L`：保存 / 恢复 JSON 存档
- `Tab`：切换视角
- `E`：开关四面体棱线显示

## 验证结果摘要
| 轮次 | EditMode | PlayMode | 场景验证与截图 | 关键指标 |
| --- | --- | --- | --- | --- |
| Round 0 (修复前) | 7/7 Passed | 3/4 Passed | — | 捕获 `TryRaycastTetraGround` 命中玩家自身胶囊体缺陷并修复为 `Physics.RaycastAll` 过滤自身 |
| Round 1 | 7/7 Passed | 4/4 Passed | Passed (6 张) | Water=221, Bed=240, Bank=85, Land=1155, Rock=33, Overlaps=0, Channels=1 |
| Round 2 | 7/7 Passed | 4/4 Passed | Passed (6 张) | 浅岸 `x=8.72, depth=0.28m` 可走；深水 `depth=0.461m` 阻挡；移除 `(8,1,5:T0)` 仅重建 1 个局部 Chunk，`BoundaryFaces 940→943`，射线 `1.700→1.500`；存档恢复一致 |
