# MemoryCleaner 渐进式深化方案

> 原则：每阶段独立可验证、可回滚，全程不破坏现有行为。改前 git 提交，改后 `dotnet test` 全绿 + 手动冒烟。

---

## 阶段 0 — 地基加固（零行为变化，纯增量）

| # | 痛点 | 改动文件 | 做法 |
|---|---|---|---|
| 0.1 | 无运行日志（容错盲区） | 新增 `Core/RunLog.cs` | 仿 CrashLog 的轻量静态类，写 `run.log`：清理触发/跳过原因/更新检查。超 1MB 滚动 |
| 0.2 | `catch { }` 空吞 | `Scheduler/CleanScheduler.cs` | Tick 的 catch 改为 `RunLog.Write` + `CrashLog.Write` |
| 0.3 | Mutex 静默退出 | `Program.cs` | 弹 MessageBox 提示"已在运行"，try/catch 包住 Global\ 前缀 |
| 0.4 | 版本号硬编码 | 新增 `Directory.Build.props` | 三处版本号收敛到一处 |

**验证**：dotnet build + dotnet test + 手动启动看 run.log

---

## 阶段 1 — 清理器接口化（打开扩展口，核心一刀）

| # | 改动 | 说明 |
|---|---|---|
| 1.1 | 新增 `Core/ICleaner.cs` + `CleanContext` | 统一清理器接口，参数收束到 CleanContext |
| 1.2 | 三个清理器 static class → sealed class : ICleaner | 各自实现 IsEnabled/IsSupported/Clean |
| 1.3 | CleanScheduler 遍历 ICleaner 列表 | 不再 if-else 硬编码，加新清理器只需新建类 |

**验证**：dotnet test + 手动触发三种清理各验证一次

---

## 阶段 2 — 调度器可测化

| # | 改动 | 说明 |
|---|---|---|
| 2.1 | CleanScheduler 构造注入 `TimeProvider` | 用 .NET 8 内置 `System.TimeProvider`，默认 `TimeProvider.System` |
| 2.2 | 构造注入 `Func<bool> isFullscreen` | 默认 `ForegroundState.IsFullscreenAppRunning` |
| 2.3 | 新增 `SchedulerTests.cs` | FakeTimeProvider + FakeCleaner，测限频/防重入/全屏跳过 |

**验证**：新测试 + 现有 TriggerTests 全绿

---

## 阶段 3 — 上帝构造器拆分（TrayAppContext）

- 拆私有方法：`BuildMenu()`、`ApplyHotkey()`、`WireSchedulerEvents()`
- 事件处理器从内联 lambda → 命名方法
- 新增 `UI/UiInvoker.cs`：捕获 UI 同步上下文，杜绝跨线程崩溃

---

## 阶段 4 — 图标重设计（app.ico + 托盘图标美化）

- 重新设计 app.ico（多尺寸 16/32/48/256）
- 优化 IconGenerator 动态生成的托盘百分比图标（更现代、更清晰）
- 统一配色方案

---

## 阶段 5 — UI 界面美化

- SettingsForm：现代化布局（卡片分组、圆角、更好的颜色）
- 所有 Form：统一字体、间距、主题色
- 可选：深色/浅色主题切换

---

## 风险与回滚

- 每阶段独立 git commit，单阶段可 revert
- 阶段 1 需要最严验证：先只改接口不动调度逻辑→测试通过→再改 RunClean→手动触发
- 阶段 0/2/3 理论零行为变化，靠测试+手动冒烟