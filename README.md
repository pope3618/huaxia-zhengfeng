# 《华夏·争锋》BattleCore 骨架（M1 W1）

手机端 3v3 半即时国风战棋的**确定性战斗核心共享类库**。纯 C#、零 UnityEngine 引用，Unity 客户端与 .NET 8 战斗校验服务共用同一份源码，满足「客户端/服务端复算一致率 100%」的验收硬指标。

## 目录结构

| 路径 | 内容 |
| --- | --- |
| `BattleCore/` | 共享类库（netstandard2.1）：Q16.16 定点数、Xorshift128、配置 DTO、单位状态、战斗模拟器、权威战报 |
| `Tests/BattleCore.Tests/` | xUnit 单测：定点数精度、PRNG 序列与状态恢复、确定性回归、能量与克制矩阵、1,000 场哈希一致率 |
| `Tools/Simulator/` | 命令行批量对战模拟器，直接读取 `Config/Tables/*.json`，输出胜率、时长与确定性门禁结果 |
| `Config/Tables/` | 已交付的 108 人技能/属性、兵种克制、12 势力机制配置表与 `manifest.json` |
| `.github/workflows/ci.yml` | 推送即跑单测与 1,000 场确定性回归 |

## 确定性约定

- **Q16.16 定点数**：高 16 位整数、低 16 位小数，战斗 tick 内禁止浮点运算；`FromFloat` 仅用于配置加载与表现层。
- **Xorshift128 PRNG**：整数位运算，seed 相同则随机序列完全一致；支持 `GetState/SetState` 供断线重连快照恢复。
- **30Hz 固定步长**：客户端只上报 `{tick, entity_id, action, target_id}` 意图，禁止上传伤害与结果。
- **稳定实体序**：输入按 `(Tick, EntityId)` 排序，单位行动按 `EntityId` 升序，选敌按 `(Row, Col, EntityId)` 稳定排序。
- **逐 tick 状态哈希**：SHA256 增量摘要覆盖 tick、PRNG 状态与全部单位关键状态；客户端预演与服务端复算比对 `HashHex`。

## 当前范围（M1 W1 骨架）

已实现：定点数、PRNG、属性派生公式、兵种克制矩阵、普攻/主动技结算、能量规则、暴击与护盾减伤、权威战报与哈希、单测与批量模拟器。

待后续里程碑实现（M2–M3）：12 势力专属机制效果器、羁绊、Buff 编排、装备/招募/关卡、服务端托管与回放协议。势力机制参数已在 `factions.json` 结构化落盘，效果器直接按 `mechanic.id` 接入即可。

## 快速验证

```bash
dotnet test Tests/BattleCore.Tests/BattleCore.Tests.csproj -c Release
dotnet run --project Tools/Simulator/Simulator.csproj -c Release -- --matches 1000
```

确定性门禁通过条件：1,000 场同 seed 双跑 `HashHex` 一致率 **100%**。

## 分支策略

- `main`：稳定基线，仅接受 PR 合并
- `feat/battlecore-skeleton`：M1 W1 骨架开发分支
