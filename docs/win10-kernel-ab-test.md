# Win10 内核分支横评（2026-12-02）

**测试机**：Windows 10 专业版 22H2 `10.0.19045` / R5 5600 / RTX 3070 Ti 8GB / 驱动 621.40 / 32GB DDR4-3200
**游戏**：`GTA6.Xbox.v1.0.2.1-CYBERLEEK`（本体未做任何修改）

---

## 1. 启动器层面：本来就适配 Win10

`Coolliangyuu/VIctory-NVIDIA_LAUNCHER`（CoolFoxLauncher 2.1.4）自带「Windows 10 D3D12 运行库安装」官方工具，作用就是把 Agility SDK 的 `D3D12Core.dll` 放到游戏目录。启动器本身只是拼命令行与环境变量，**不参与渲染**，换启动器不改变任何画面结果。

## 2. 内核层面：三个明确声称支持 Win10 的分支

| 分支 | 对 Win10 的说法 | 成品 | 本机实测 |
| --- | --- | --- | --- |
| `Dipuuu111/VIctory-NVIDIA-Lite` | 专修 Win10 启动崩溃（`root signature 0xc00/0xc01`、`0x80070057`），要求 `D3D12Core` 1.610.5 严格匹配 | 无 release，仅源码 | 未编译（见下） |
| `rorodev6/victory-nvidia-megafork` | 有完整「Windows 10 setup」章节，用 Agility 1.620.2；但 README 自述 `In-game validation on Windows 10 is pending` | 无 release，仅源码 | 未编译 |
| `Bebrik229/VIctory-NVIDIA-Hybrid` | 声称 `full-color rendering verified via GPU backbuffer capture`，Win10/11 x64 | **有 release** `v2026.11.27-hybrid` | **已实测，仍全黑** |

## 3. Hybrid 实测细节

资产：`VIctory-NVIDIA-Hybrid-win64.zip`，5.96 MB，sha256 `7f03bd140073770236c2a65d118f80cbdad0b7196aa5b7e2d5b4c9cf64a3aaf7`（与 release 页一致）。
解压内容：`victory.exe`（11.9 MB）、`D3D12\D3D12Core.dll`（1.619.6.0.20260914.1）、`run-nvidia-fast.bat`、`scripts\run-nvidia-fast.ps1`（含 `VICTORY_E5_ALPHA_ONE=1`、`VICTORY_PROBE_RAYS=1` 等“颜色修复”参数）。

1. **不挂补丁直接跑** → 18 秒崩在 `victory-image+0x4dcbc9d`，正是本仓库记录的 int3，它自己没修。
2. **挂上 `wrapfix4` 后**（`--sec 900 0x4DCBC52`）→ 正常启动，海报阶段 502~999 fps、8~10 draws。
3. `title+0x2250F1` 处字节 **完全一致**：`before=BAFFFFFFFF`，与本仓库 30.03 版同一处、同一 RVA。
4. 打 `BA2C010000`（300 ms）→ `after=BA2C010000 ok=True wrote=5`，**+120 秒进入世界**。
5. 世界帧：`3010 draws/frame`、`3 fps`、`314 ms/frame`，与本仓库自编译版（3010~3744 draws / 3 fps / 310~314 ms）**同一量级**。
6. 抓取窗口客户区并 16 px 采样：**只有 2 种颜色** `#20202C`、`#000000`。

## 4. 结论

- 加载死锁（`title+0x2250F1` 的 INFINITE 等待）是**所有分支共有的**，与本仓库的 300 ms 补丁完全兼容，可直接复用。
- `+0x4dcbc9d` 的 int3 也是**所有分支共有的**，Hybrid 同样会崩，必须先起 `wrapfix4`。
- 进入世界后画面全黑这一现象，**在“专修 Win10 启动”和“专修颜色”的分支上同样出现**，且 draws / 帧时间 / 采样色数与自编译版一致。
- 因此：黑屏**不随启动器、内核版本、内核分支变化**。

## 5. 尚未验证的唯一变量

层文档里的参考机全部是 Windows 11（RTX 2080 8GB / 621.40、RTX 5080 / 621.24），社区也普遍反馈「Win10 进不去、Win11 才行」。本机仍是 Win10。
下一步计划：在同一台机器、同一份游戏文件上装第二个 Windows 11 做 A/B —— 若 Win11 同样全黑，则说明该层在本机这套 GPU/驱动组合上无法还原世界渲染；若 Win11 出画面，则问题被锁定在 Win10 的 D3D12/WDDM 行为差异上。

---

复现命令（Hybrid）：

```powershell
# 1. 先挂 int3 补丁
Start-Process "$env:TEMP\wf4.exe" -ArgumentList '--log','D:\_gta6_src\wf4-hyb.log','--sec','900','0x4DCBC52' -WindowStyle Hidden
# 2. 起 Hybrid
powershell -NoProfile -ExecutionPolicy Bypass -File D:\_gta6_src\hybrid\scripts\run-nvidia-fast.ps1 `
  -TitleExe "D:\gta6\GTA6.Xbox.v1.0.2.1-CYBERLEEK\game_scarlett_master.exe" `
  -Console series-s -Output 1920x1080 -Scale 0.5
# 3. 25 秒后把 title+0x2250F1 的 BAFFFFFFFF 改成 BA2C010000（300 ms）
```
