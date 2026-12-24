# 铸军纪元

当前仓库包含第一个可交付版本的核心规则骨架和 Unity 演示场景。工程按本机 Unity Hub 版本清单中可识别的 Unity 2022.3.62f3 生成。

## 当前范围

- 21 个基础兵种配置，含三族、近远程分类、攻击类型、护甲类型和 3×3 克制表
- 合法 7 卡组校验与电脑分池随机抽卡
- 双方初始生命、金币和金币上限
- 6×8 石像格盘
- 建造、首产前移动、首产前原价出售、首产后半价出售和过期报价拒绝
- 35 秒首波、27 秒增援、旧兵跨波保留、暂停前置的核心时钟接口
- Unity OnGUI 规则演示场景，可建造骑士和弓箭手、推进时间、暂停、变速和重开

尚未接入正式美术、完整战斗索敌和伤害、阵法、进化、策略、法术、完整电脑决策和正式 Windows 构建流程。这些按 `PLAN.md` 的 C06 以后继续实现。

## 核心规则测试

需要 .NET 8 SDK。

```powershell
dotnet run --project Core.Tests/Core.Tests.csproj
```

预期输出为 `Core tests passed`。

## Unity

用 Unity 2022.3.62f3 打开仓库目录。打开 `Assets/Scenes/Main.unity`，运行场景即可看到规则验证面板。当前工作环境没有安装 Unity Editor，因此尚未执行编辑器导入、PlayMode 或 Windows 构建验证。

## 提交顺序

- `feat: add core rules and tests`
- `feat: add Unity demo scene`
- `docs: add first deliverable readme`

每个提交均保持可回滚和可单独检查。
