# Helium · 任务一：四面体沙子与重力规则（Unity 6 / 原生 C#）

独立 Unity 6 测试工程（`6000.7.1f1`），严格以 **(格坐标 `Vector3Int`, 四面体编号 `0..5`)** 作为最小占用与碰撞单位，**禁止将整格作为最小占用单位**。

## 几何分解（Kuhn 六四面体）

单位格 `[0,1]^3` 仅作索引；角点编号为 `x + 2y + 4z`（`x, y, z ∈ {0, 1}`），Unity `+Y` 向上：

| 编号 | 顶点索引 | 质心 (局部) | 半柱归属 | 竖直序 | 体积 |
|---|---|---|---|---|---|
| `T0` | `(0, 1, 3, 7)` | `(0.75, 0.50, 0.25)` | `A (x >= z)` | 中 (1) | `1/6` |
| `T1` | `(0, 1, 5, 7)` | `(0.75, 0.25, 0.50)` | `A (x >= z)` | 底 (0) | `1/6` |
| `T2` | `(0, 2, 3, 7)` | `(0.50, 0.75, 0.25)` | `A (x >= z)` | 顶 (2) | `1/6` |
| `T3` | `(0, 4, 6, 7)` | `(0.25, 0.50, 0.75)` | `B (z >= x)` | 中 (1) | `1/6` |
| `T4` | `(0, 4, 5, 7)` | `(0.50, 0.25, 0.75)` | `B (z >= x)` | 底 (0) | `1/6` |
| `T5` | `(0, 2, 6, 7)` | `(0.25, 0.75, 0.50)` | `B (z >= x)` | 顶 (2) | `1/6` |

## 物理与确定性规则

- **扫掠碰撞判定**：在 `TetrahedronGeometry` 中通过 3D SAT（分离轴定理）对向下扫掠凸棱柱 `conv(T_a, T_a + (0,-1,0))` 与邻域 `[-1..1]^3 × 6` 个候选四面体求严格内部重叠，动态推导出每件四面体的 3 个精确阻挡项；半柱 `A` 与 `B` 之间、以及水平相邻格之间均无穿透碰撞。
- **保留形状与编号**：每次固定步 `FixedStep()` 只在确认全部实际四面体阻挡项均为空时将沙四面体移动至 `(cell.x, cell.y - 1, cell.z, tetraId)`，全程保留 `PieceId`、`TetraId` 和材质，零穿透、零复制、零丢失。
- **确定性更新序**：`Cell.y` 升序 → `VerticalRank` 升序（底→中→顶）→ `Cell.z` 升序 → `Cell.x` 升序 → `TetraId` 升序。
- **保存/重载**：`TetraSaveSystem` 使用原生 `JsonUtility` 原子写入 JSON，恢复时校验 schema、边界、重复槽位、重复 `PieceId`、`nextPieceId` 与 64-bit FNV-1a 状态哈希。

## 目录结构

- `Assets/Scripts/Core/`
  - `TetraPiece.cs` — `TetraKey`、`TetraPiece`、`TetraMaterial`、`TetraMoveRecord`
  - `TetrahedronGeometry.cs` — 6 四面体拓扑、外法线、体积、3D SAT 扫掠碰撞与网格/线框生成
  - `TetraWorld.cs` — 按 `(cell, tetraId)` 索引的世界状态、固定步仿真、支撑拆除、不变量检查与 FNV-1a 哈希
  - `TetraSaveSystem.cs` — JSON 序列化、原子写入与损坏拒绝校验
  - `DemoScenarios.cs` — 四分区可视化演示场景（独立下落 / 同格局部缺口 / 同格独立支撑拆除 / 多件确定性堆叠）
- `Assets/Scripts/Runtime/`
  - `TetraWorldView.cs` — 程序化扁平着色四面体网格、边线框、单元索引笼与可点击支撑碰撞体
  - `TetraSandController.cs` — 运行时固定步控制、键盘/按钮交互、鼠标点击拆除支撑与 HUD
- `Assets/Scripts/Editor/`
  - `TetraSandSceneBuilder.cs` — 一键构建场景、运行两轮验证、渲染截图、导出 `.unitypackage`
  - `TetraSandTests.cs` — 7 项自动化测试 × 连续 2 轮一致性校验
- `Assets/Scenes/TetraSandDemo.unity` — 可见演示场景
- `Exports/HeliumTask1TetraSand.unitypackage` — 可直接导入的资源包
- `VerificationOutput/` — 两轮报告 (`test_report.md` / `test_report.json`)、逐 tick 移动轨迹、存档 JSON 及 7 张截图

## 运行与复现

### Unity Editor 内操作
1. 打开 `/Volumes/hamelin-ssd/gemini工作区/helium-task1-sand`（Unity `6000.7.1f1`）。
2. 打开 `Assets/Scenes/TetraSandDemo.unity` 并点击 Play：
   - `Space` 播放/暂停，`N` 单步推进
   - `1` / `2` / `3` 拆除对应支撑四面体，或**直接左键点击青色支撑四面体**
   - `S` 保存 JSON，`L` 清空并重载 JSON，`R` 重置场景
   - 右键拖拽旋转视角
3. 顶部菜单 `Helium/TetraSand/` 可重建场景、重跑两轮验证、重拍截图或重导 `.unitypackage`。

### 命令行批处理复现
```bash
"/Volumes/hamelin-ssd/Unity/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity" \
  -batchmode -quit \
  -projectPath "/Volumes/hamelin-ssd/gemini工作区/helium-task1-sand" \
  -executeMethod HeliumTetraSand.Editor.TetraSandSceneBuilder.RunBatchAll \
  -logFile "/Volumes/hamelin-ssd/gemini工作区/helium-task1-sand/VerificationOutput/unity_batch_v2.log"
```

## 本次验证结果摘要

- Unity `6000.7.1f1` 编译：`0` error，`0` warning，退出码 `0`。
- 自动化测试：Round 1 `7/7 PASS`，Round 2 `7/7 PASS`，两轮所有哈希、计数与 57 步逐帧移动轨迹完全一致。
  - Initial Hash: `DA46263047C9F727`
  - Pre-Removal Hash: `DADBEC529A3C35D5`
  - Post-Remove-A Hash: `206FCD8AEE98453C`
  - Final Hash: `F48982118EBCA5CF`
  - Move Trace Hash: `5DD9AE41487175B0`
  - Final Pieces: total `67`（sand `23`、rock `43`、support `1`）
