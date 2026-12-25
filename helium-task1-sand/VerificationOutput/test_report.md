# Helium Task 1 — 四面体沙子与重力规则 自动化验证报告

- **Unity 版本**: `6000.7.1f1`
- **运行时间 (UTC)**: `2026-12-25T12:07:59.3942410Z`
- **两轮全部通过**: `PASS`
- **两轮结果完全一致**: `YES` — Round 1 and Round 2 match bit-for-bit across all hashes, piece counts, and tick-by-tick move traces.

## Round 1 (7/7 passed)

- Initial Hash: `DA46263047C9F727`
- Pre-Removal Hash: `DADBEC529A3C35D5`
- Post-Remove-A Hash: `206FCD8AEE98453C`
- Final Hash: `F48982118EBCA5CF`
- Move Count: `57`, Move Trace Hash: `5DD9AE41487175B0`
- Final Pieces: total=`67`, sand=`23`, rock=`43`, support=`1`

| Test | Result | Details |
|---|---|---|
| `01_Geometry_Decomposition_And_SAT_Blockers` | PASS | 6/6 volumes=1/6 (sum=1.0), 24/24 normals outward, 15/15 static pairs disjoint, 6/6 SAT swept blocker sets exact. |
| `02_Independent_Sand_Tetrahedra_Falling` | PASS | All 6 tetrahedron shapes (T0..T5) fell independently from y=4 to y=1 preserving IDs and shapes, zero rock penetration. |
| `03_Local_Gap_vs_Solid_Support_And_AntiTunnel` | PASS | Verified half-cell local gap pass-through, solid support block, below-rock same-cell drop, and zero mid-sweep tunneling. |
| `04_Remove_Single_Support_Partial_Cell` | PASS | Removing (6,2,1;T2) dropped only the 3 half-A pieces to y=1 while keeping half-B pinned at y=3; removing (6,2,1;T5) then dropped half-B cleanly. |
| `05_Deterministic_MultiPiece_Order` | PASS | Identical 19-move deterministic sequence across repeated runs and reversed spawn order. |
| `06_Save_Reload_And_Continuation_Recovery` | PASS | Mid-fall save/reload exact match (70 pieces, hash 09EE81F62AD9F242); post-reload continuation matched over 18 moves; corruption rejected. |
| `07_Showcase_Full_Conservation_And_Trace` | PASS | Conserved 23 sand & 43 rock across 57 moves, final hash=F48982118EBCA5CF, trace=5DD9AE41487175B0. |

## Round 2 (7/7 passed)

- Initial Hash: `DA46263047C9F727`
- Pre-Removal Hash: `DADBEC529A3C35D5`
- Post-Remove-A Hash: `206FCD8AEE98453C`
- Final Hash: `F48982118EBCA5CF`
- Move Count: `57`, Move Trace Hash: `5DD9AE41487175B0`
- Final Pieces: total=`67`, sand=`23`, rock=`43`, support=`1`

| Test | Result | Details |
|---|---|---|
| `01_Geometry_Decomposition_And_SAT_Blockers` | PASS | 6/6 volumes=1/6 (sum=1.0), 24/24 normals outward, 15/15 static pairs disjoint, 6/6 SAT swept blocker sets exact. |
| `02_Independent_Sand_Tetrahedra_Falling` | PASS | All 6 tetrahedron shapes (T0..T5) fell independently from y=4 to y=1 preserving IDs and shapes, zero rock penetration. |
| `03_Local_Gap_vs_Solid_Support_And_AntiTunnel` | PASS | Verified half-cell local gap pass-through, solid support block, below-rock same-cell drop, and zero mid-sweep tunneling. |
| `04_Remove_Single_Support_Partial_Cell` | PASS | Removing (6,2,1;T2) dropped only the 3 half-A pieces to y=1 while keeping half-B pinned at y=3; removing (6,2,1;T5) then dropped half-B cleanly. |
| `05_Deterministic_MultiPiece_Order` | PASS | Identical 19-move deterministic sequence across repeated runs and reversed spawn order. |
| `06_Save_Reload_And_Continuation_Recovery` | PASS | Mid-fall save/reload exact match (70 pieces, hash 09EE81F62AD9F242); post-reload continuation matched over 18 moves; corruption rejected. |
| `07_Showcase_Full_Conservation_And_Trace` | PASS | Conserved 23 sand & 43 rock across 57 moves, final hash=F48982118EBCA5CF, trace=5DD9AE41487175B0. |

