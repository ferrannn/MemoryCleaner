# MemoryCleaner 安全审计与加固记录

> 审计对象：MemoryCleaner **v1.36** 源码
> 审计时间：2026-08-01
> 加固版本：**v1.3.7**（SHA-256 侧车校验）→ **v1.3.7.1**（改为 GitHub API digest 校验，见第八节）
> 审计范围：全部业务源码（17 个文件）+ Native 声明 + manifest + git 历史

---

## 一、结论

**未发现后门或恶意代码。**

程序仅有的外联是 GitHub Releases 检查/下载（`UpdateChecker`/`DownloadMirror`，全是公开域名）、注册表自启、以及清理功能本身，**无隐藏的命令回连、数据外传、加密字符串或混淆**。git 历史 13 次提交全部是正常功能迭代，无可疑"埋点"提交。

但**自动更新机制存在高危漏洞**——攻击者只需投递一个恶意 exe 替换 GitHub release 资产（攻破仓库 / 劫持第三方镜像 / DNS 污染任一环），用户点击"更新"或开机自检到"新版本"后，就会**以管理员权限执行该 exe**（程序 `highestAvailable` 运行，见 `app.manifest`）。

---

## 二、漏洞清单（审计时状态）

### 🔴 高危

#### 1. 自动更新 = 无签名校验的 RCE（`UpdateChecker.cs` / `TrayAppContext.cs`）

- 从 `api.github.com`（或镜像 `gh-api.p3terx.com`）拉最新版信息，**没有校验发布者身份**——只要 API 返回"版本号更高、带 .exe 资产"的 release 就信。
- 下载的 `.exe` **只校验大小**（`asset.Size`），不校验 SHA-256、不做 Authenticode 签名。
- 任何能投递该 release 的第三方镜像（代码明文列出 `gh-proxy.com`、`ghfast.top`、`ghproxy.net`、`gh.llkk.cc`）都能被换成恶意 exe。
- 下载的 exe 通过 `powershell.exe -ExecutionPolicy Bypass -WindowStyle Hidden` 启动的自替换脚本执行。
- manifest 是 `highestAvailable` → 整个链路 = **"HTTPS 上的任意文件下载 → 管理员权限执行"**，典型供应链攻击形态。

**修复**：见第三节「本次加固」。

#### 2. 更新脚本落 %TEMP% + 直接执行 = 本地提权 / 代码注入（`UpdateChecker.cs`）

```csharp
string ps1 = Path.Combine(Path.GetTempPath(), "mc_update.ps1");   // 固定文件名
await File.WriteAllTextAsync(ps1, ...);
Process.Start(new ProcessStartInfo {
    FileName = "powershell.exe",
    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\"", ... });
```

- 脚本写入 `%TEMP%\mc_update.ps1`，**文件名固定**。多用户系统里低权限用户可**预置同名文件**，管理员更新时 powershell 执行的就是攻击者的脚本。
- 更新会**静默创建** `exe.bak`（原 exe 备份）留在程序目录——可被利用的持久化点。

**修复**：彻底不落盘，见第三节。

### 🟠 中危

#### 3. 更新机制对路径的注入防护不完整（`UpdateChecker.cs`）

只拒绝单引号 `'`，但 PS1 里路径是 `'{path}'` 单引号包裹——**反引号、`$`、换行、`$( )`、双引号**都未被拦截，会直接进入脚本字符串，构成 PowerShell 注入。

**修复**：路径改环境变量传递，脚本体内零插值（见第三节）。

#### 4. 信任第三方加速镜像下载可执行文件

`DownloadMirror.cs` 让用户（或自动测速）选择第三方加速源下载**将要被执行的 exe**。这些源本身是不可信代理，结合漏洞 1 等于默认允许从不受信任的来源更新到管理员权限。

**修复**：校验文件只走 GitHub 直连，镜像仅加速 exe 载荷（见第三节）。

#### 5. 便携模式 = 低权限用户向管理员进程注入配置（`AppPaths.cs` + `TrayAppContext.cs`）

便携模式下配置写在 exe 同目录，`UpdateChecker` 会把**该目录里的 `*.new` 自动替换 exe**。若程序安装在人人可写的目录，低权限用户可预置 `config.json`（开启 `KillHighUsageProcesses` + 低阈值 → 管理员进程杀指定进程；或 `CheckUpdateOnStartup=true` 配合镜像链路执行恶意 exe）。

**状态**：**未在本轮修复**（见第五节「遗留项」）。

#### 6. 杀进程功能本身：进程名误杀 + 保护名单可绕过（`ProcessKiller.cs`）

- 按**进程名**匹配保护名单。恶意进程改名成 `explorer`/`svchost` 会被"保护"——保护逻辑反过来可被绕过。
- 阈值 8 GB、白名单默认空，配合漏洞 5 的配置注入，可让管理员进程结束任意进程。
- 正面：默认关闭、需确认对话框、UI 可预览——这部分做的是对的。

**状态**：**未在本轮修复**（见第五节）。

### 🟡 低危 / 健壮性

- **热键注册无输入校验**（`HotkeyWindow.cs`）：`HotkeyValue` 直接来自 config，恶意 config 可构造 `MOD_WIN` 等组合，注册系统级快捷键——DoS 骚扰，无提权。
- **下载目标符号链接**（`UpdateChecker.cs`）：`File.Create(currentExe + ".new")` 若不防符号链接，低权限用户可预置指向任意文件的链接，用下载内容覆盖任意文件。
- **`SystemCacheCleaner` 激进模式**：完整清空会释放系统文件缓存，对数据库/IDE 等有性能影响（温和模式是默认，此点已处理得当）。

---

## 三、本次加固（v1.3.7）

### 3.1 加固概览

| 漏洞 | 修复 |
|---|---|
| exe 只比大小，无内容校验 → 供应链 RCE | 每个 release 附带 `.sha256` 文件，SHA-256 强制校验（fail-closed） |
| 镜像源可篡改将被执行的 exe | `.sha256` 只走 GitHub 直连，绝不经镜像；exe 仍可镜像加速 |
| 脚本落 `%TEMP%` 固定名 → 本地提权 | 彻底不落脚本文件，`-EncodedCommand` + 环境变量传路径 |
| 路径含 `$`/反引号 → PowerShell 注入 | 路径全走环境变量，脚本体内零插值；单引号路径拦截移除 |

### 3.2 新数据流

```
TrayAppContext.CheckForUpdateAsync
  1. release = GetLatestReleaseAsync()                    （不变，API + API 镜像）
  2. IsNewer(release)                                     （不变）
  3. (exe, checksum) = PickUpdateAssets(release)          【新】exe 资产 + .sha256 资产
  4. expectedSha256 = FetchChecksumAsync(checksum, exe.Name)
       - 用 checksumAsset.DownloadUrl 原样直连（github.com release 资产）
       - TryParse 解析，校验文件名 == exe.Name
       - 任何失败 → null（fail-closed）
  5. null → 提示"无法获取官方 SHA-256 校验文件，已禁用自动更新" + 打开发布页；return
  6. 有值 → 现有"发现新版本"提示 → UpdateDownloadForm(exe, expectedSha256, …)
  7. 表单：选镜像 → 下载 → 边流式计算 SHA-256 → 比对 → -EncodedCommand 自替换
  8. ExitThread()                                         （不变）
```

**信任锚**：`checksumAsset.DownloadUrl`（GitHub release 资产直链）。`FetchChecksumAsync` 绝不调用 `mirror.Build`，被劫持的镜像前缀永远喂不进绑定哈希。镜像仅加速 exe 载荷本身。

### 3.3 改动文件

| 文件 | 改动 |
|---|---|
| `src/MemoryCleaner/Core/ChecksumVerifier.cs` | **新增**。纯逻辑：`IsValidSha256Hex` / `TryParse` / `ComputeSha256` / `ConstantTimeEquals`，全部 fail-closed |
| `src/MemoryCleaner/Core/UpdateChecker.cs` | 新增 `PickChecksumAsset` / `PickUpdateAssets` / `FetchChecksumAsync`；重写 `DownloadAndApplyAsync`（`expectedSha256` 参数、`IncrementalHash` 流式校验、`-EncodedCommand` + 环境变量自替换） |
| `src/MemoryCleaner/Core/DownloadMirror.cs` | 文档注释：镜像前缀仅用于 exe 载荷，校验和永远直连 |
| `src/MemoryCleaner/UI/UpdateDownloadForm.cs` | 构造函数接收校验和；null 时禁用下载 + 状态提示；`StartAsync` 加防御纵深 |
| `src/MemoryCleaner/TrayAppContext.cs` | `CheckForUpdateAsync` 按新数据流重写，fail-closed |
| `src/MemoryCleaner/MemoryCleaner.csproj` | 版本 1.3.6 → 1.3.7；新增 `InternalsVisibleTo` |
| `tests/MemoryCleaner.Core.Tests/` | **新增** xunit 测试项目（37 个用例，全绿） |
| `tools/make-sha256.ps1` | **新增**发布辅助脚本，生成 `.sha256` 侧车文件 |

### 3.4 fail-closed 语义（全部拒绝更新）

1. release 无 `.sha256` 资产
2. 校验文件拉取 HTTP 错误 / 超时 / 重定向到错误页
3. 内容空 / 损坏 / 仅 BOM
4. 无 64-hex 行 / 文件名不匹配 / 多个裸哈希
5. 下载后哈希 ≠ 期望值 → 删 `.new` + 明确报错
6. 入口校验 `expectedSha256` 非 64-hex → 不开始下载

### 3.5 审查中发现并修复的真实 bug

**`-WindowStyle Hidden` 命令行参数会让 `-EncodedCommand` 脚本静默不执行。**

- 实测（Win11 + Windows PowerShell 5.1，用临时 C# 程序逐字复刻生产启动代码）：`Arguments` 里带 `-WindowStyle Hidden` → 子进程退出码 -1、替换不执行、无任何输出；去掉该参数（保留 `CreateNoWindow` + `WindowStyle` 属性）→ 替换/备份/重启全部成功。
- 影响：旧实现下更新会**假成功**——用户看到"更新完成"但 exe 未替换。
- 已修复：`Arguments` 只保留 `-NoProfile -ExecutionPolicy Bypass -EncodedCommand {cmd}`，隐藏窗口靠 `CreateNoWindow=true` + `WindowStyle=Hidden` 属性。

---

## 四、验证

- ✅ `dotnet build MemoryCleaner.sln -c Release`：0 警告 0 错误
- ✅ `dotnet test tests/MemoryCleaner.Core.Tests`：37/37 全绿
  - `ChecksumVerifierTests`：TryParse 各种格式/失败、ComputeSha256 已知向量、ConstantTimeEquals
  - `UpdateAssetTests`：PickChecksumAsset / PickUpdateAssets 资产配对
- ✅ 自替换机制实测（临时 C# 程序复刻生产启动代码）：含空格 & 特殊字符路径下替换、备份、`.new` 清理全部通过
- ✅ `make-sha256.ps1` 生成的侧车文件哈希与 `Get-FileHash` 一致、格式为 `TryParse` 接受

---

## 五、遗留项（未在本轮修复，建议下一轮处理）

> 状态更新（v1.5.0 / v1.5.1 处理记录）：第 1/3/4 项已处理 ✅；第 2 项**评估后决定保持现状**（见下方"按名字保护：保留的取舍"）。

| # | 问题 | 风险 | 状态 |
|---|---|---|---|
| 1a | `.new` 符号链接覆盖任意文件（更新下载落盘） | 中 | ✅ v1.5.1 `OpenNewExclusive`：删除已存在 `.new`（删链接本体不跟随）+ `FileMode.CreateNew` 独占创建，被再次预置即抛错 fail-closed（更新守护事项：#1b） |
| 1b | 便携模式 / 可写安装目录下低权限用户可注入 `config.json`（篡改清理参数/诱导行为）或预置符号链接 | 中 | ✅ v1.5.1 `ConfigFile.WriteAtomic`：写临时文件 + `File.Move` 原子替换——Move 覆盖会替换 config.json **本体**（含符号链接）不跟随，杜绝"写配置→覆盖任意文件"；顺带避免写半途崩溃损坏配置。注入内容层面由 `Sanitize` 钳制兜底 |
| 2 | 杀进程按进程名匹配，保护名单可被同名恶意进程绕过 | 中 | ⚠️ 保持现状（见下方说明） |
| 3 | 自替换后 `Start-Process` 重启失败被 `try{}catch{}` 吞掉，用户看到"更新完成"但程序没起来 | 低 | ✅ v1.5.0 失败写 `%TEMP%\mc-update-fail-*.log`；v1.5.1 额外写 `<exe>.update-failed` 标记，下次启动弹窗告知 |
| 4 | 热键 `HotkeyValue` 来自 config 无输入校验 | 低 | ✅ v1.5.0 `Sanitize` 钳制 + `HotkeyWindow` 双保险（见 HotkeyRules） |

### 按名字保护：保留的取舍（f/k 评估于 v1.5.1）

原审计 #6 / 遗留项 #2 提出：保护名单按进程**名**匹配，恶意进程改名成 `svchost`/`explorer` 就能"混进保护名单"。

**结论：这是保守设计的自然结果，不是可利用漏洞，决定不改为路径校验。**

- 威胁方向是"受害者进程因误判而**不被清理**"（攻击者伪装关键进程名 → 我们更不杀它），对系统**无害**；恶意进程伪装成关键名不会获得任何我们没有的能力。
- 若改为"仅当可执行路径在系统目录才算关键进程"，反而引入误杀窗口：合法驻留系统目录外的同名进程（如用户目录里的同名工具）会失去保护，且读取路径本身需要额外句柄与权限。
- 现有纵深已足够：结束进程默认关闭、开启需二次确认、默认 8GB 阈值、白名单可加、仅提示模式可选。在这些前提下，最坏后果也只是"某个进程没被清理"，远小于误杀风险。

因此保持"宁可不动"语义，不做路径校验。

### v1.5.1 处理留档（实现细节取舍）

- **`.new` 悬挂符号链接 DoS（可接受，已 ES 记录）**：指向不存在目标的悬空 `.new` 链接会使 `File.Exists` 为 false、`CreateNew` 抛 IOException，重试 3 次后本次更新失败（fail-closed）直到手动清理——攻击者只能阻止某目录自动更新，属可接受取舍。
- **`File.Delete` 静默吞异常（可接受）**：后续 `CreateNew` 仍会抛 IOException 且受 `retryCount` 上限约束，不构成绕过，失败方向始终安全（拒绝更新而非覆盖任意文件）。

---

## 六、发布要求

### v1.3.7（侧车校验）

v1.3.7 要求每个 GitHub release **必须附带 `.sha256` 侧车文件**，否则所有 v1.3.7 客户端自动更新被冻结（fail-closed）。

```powershell
# 对每个要上传的产物执行一次
powershell -ExecutionPolicy Bypass -File .\tools\make-sha256.ps1 -Path .\publish-lean\MemoryCleaner.exe
```

把生成的 `MemoryCleaner.exe.sha256` 一起传到 GitHub Release。侧车文件格式：小写 64 位十六进制 + 双空格 + 文件名，ASCII 无 BOM 无换行——与 `ChecksumVerifier.TryParse` 接受格式一致。

### v1.3.7.1（API digest 校验，侧车可选）

v1.3.7.1 起客户端改用 **GitHub API 返回的资产 `digest`** 做校验，**不再强制要求侧车文件**。release 只需传 exe；侧车可作为可选兜底继续上传（客户端仍优先用 digest）。详见第八节。

---

## 七、风险 / UX 行为变化（诚实说明）

- **最大变化**：GitHub 直连不可达的网络（恰是当初加镜像服务的受众）将无法自动更新——校验和拿不到即拒绝，提示"请手动访问发布页下载"。这是接受的取舍：镜像不能成为完整性锚点。
- **旧客户端无感**：已发 v1.3.6 走旧的大小校验升级到 1.3.7，兼容。
- **启动自动检查（manual:false）**：有新版本但校验和取不到 → 静默跳过。fail-closed，UX 更合理。
- **延迟**：提示"发现新版本"前多一次小的直连请求（典型 <1s，GitHub 直连挂时最坏 15s——此时反正拒绝更新）。
- **路径边界**：含单引号/引号的路径从"拒绝"变为"允许"（环境变量安全携带）；不再写临时 `.ps1`；`.bak` 备份保留。
- **镜像被篡改**：现在得到清晰"SHA-256 校验不通过…换源重试"，镜像只做速度特性，永非信任边界。

---

## 八、v1.3.7.1 加固：改用 GitHub API digest 校验（方案 B）

### 8.1 动机

v1.3.7 用 `.sha256` 侧车文件做校验，要求发布时每个 exe 额外传一个侧车（共 4 个文件）。用户希望**少两个文件**。

方案 B 利用一个决定性事实：**GitHub 服务器在上传每个 release 资产时，会自动计算并存储其 SHA-256 `digest`**，随 API 响应返回。这意味着：

- 校验哈希**内建在 GitHub API 里**，发布者无法伪造（想改 digest 只能改 GitHub 上的文件本身，那会改 digest）
- 版本检查的 API 响应已含 digest → **零额外请求**
- release 只需传 exe，**不需要侧车文件**

### 8.2 新数据流

```
TrayAppContext.CheckForUpdateAsync
  1. release = GetLatestReleaseAsync()                    （不变，API + API 镜像）
  2. IsNewer(release)                                     （不变）
  3. (exe, expectedSha256) = PickUpdateAssetsAsync(release)
       - 主路径：ParseDigest(exe.Digest)    —— exe 资产自带 GitHub API digest
       - 兜底：digest 缺失时，若发布者仍传 .sha256 侧车资产 → FetchChecksumAsync 直连拉取解析
  4. expectedSha256 == null → fail-closed：提示手动下载，打开发布页；return
  5. 有值 → 现有"发现新版本"提示 → UpdateDownloadForm(exe, expectedSha256, …)
  6. 表单：选镜像 → 下载 → 边流式计算 SHA-256 → 比对 → -EncodedCommand 自替换
  7. ExitThread()                                         （不变）
```

### 8.3 关键改动

| 文件 | 改动 |
|---|---|
| `src/MemoryCleaner/Core/UpdateChecker.cs` | `ReleaseAsset` 加 `digest` 字段（`JsonPropertyName("digest")`）；新增 `ParseDigest`（只认 `sha256:` 前缀 + 64-hex）；`PickUpdateAssets` → `PickUpdateAssetsAsync`，返回 `(Exe, ExpectedSha256)`，主路径 digest、兜底侧车 |
| `src/MemoryCleaner/TrayAppContext.cs` | `CheckForUpdateAsync` 改调 `PickUpdateAssetsAsync`，digest 主路径 + 侧车兜底 |
| `src/MemoryCleaner/MemoryCleaner.csproj` | 版本 1.3.7 → **1.3.7.1** |
| `tests/MemoryCleaner.Core.Tests/` | 适配新签名；新增 `ParseDigest` 测试、`PickUpdateAssetsAsync` 主/兜底测试、JSON 反序列化映射测试（**47 个用例全绿**） |
| `CLAUDE.md` | 安全约束更新：校验来源改为 digest 主路径 + 侧车兜底；发布不再强制侧车 |

### 8.4 安全语义

- **主路径**：`exe.Digest` 来自 GitHub API，服务器计算 → 与 v1.3.7 的侧车相比，**信任链更短、发布者伪造面更小**。
- **兜底**：API 镜像不返回 digest 时，回退拉 `.sha256` 侧车（若发布者传了）。两条路径都**绝不套镜像前缀**，fail-closed 不变量不变。
- **诚实说明的风险**：`digest` 不在 GitHub 公开 API 契约里（较新字段），部分镜像/代理可能不返回。兜底路径已覆盖；若既不返回 digest 又无侧车 → 拒绝更新（fail-closed）。

### 8.5 版本升级路径

- **v1.3.6 → v1.3.7.1**：v1.3.6 走旧的大小校验直接升到 1.3.7.1，无门槛。
- **v1.3.7 → v1.3.7.1**：v1.3.7 客户端 `IsNewer` 用 `Version` 比较，`1.3.7.1` > `1.3.7` → 触发升级。新客户端用 digest 校验。
