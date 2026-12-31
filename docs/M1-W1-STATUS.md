# M1 W1 交付状态

## 已交付

- `BattleCore/`：Q16.16 定点数、Xorshift128、配置 DTO、30Hz 确定性 `BattleSimulator`、权威战报与 SHA256 逐 tick 哈希
- `Tests/BattleCore.Tests/`：定点数、PRNG、确定性回归（含 1,000 场双跑哈希一致率 100%）、能量与克制矩阵
- `Tools/Simulator/`：命令行批量对战，加载 `Config/Tables/*.json` 输出胜率、时长与确定性门禁
- `Config/Tables/`：108 人技能/属性、兵种克制矩阵、12 势力机制与 `manifest.json`（sha256）

## 待补

1. **GitHub Actions CI**：`.github/workflows/ci.yml` 已就绪但暂未入库，推送需 PAT 具备 `workflow` scope；补齐后放回该路径即可自动跑单测与 1,000 场模拟。
2. **本地编译验证**：开发环境未装 .NET 8 SDK，首次编译与测试以 CI 或装有 SDK 的机器为准。
3. **M2 实现项**：12 势力机制效果器、羁绊、Buff 编排、装备/招募/关卡、服务端托管与回放协议。

## 确定性验收口径

同 seed + 同输入序列，客户端预演与服务端复算 `HashHex` 一致率 100%；1,000 场自动对战零差异。
