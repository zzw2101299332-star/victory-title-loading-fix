# VIctory-NVIDIA 30.03 在 Windows 10：加载死锁定位 + 世界帧全黑证据

非官方个人研究留档。**不包含、不提供任何游戏文件。**

硬件：Ryzen 5 5600 / RTX 3070 Ti 8GB / 32GB DDR4-3200 / Win10 22H2 19045 / 2560x1440。
兼容层：`victory.exe` 30.03（16,770,560 B）。D3D12 运行时 1.614.1 与 1.620.2 均试；驱动 566.36 与 621.40 均试；`--console series-s` 与 `series-x` 均试。

---

## 1. 现象

进游戏后窗口在 2~3 张官方海报间循环，标题栏显示 `30 fps 33.3 ms/frame 8~11 draws/frame`，永远不进入世界。进程不崩、CPU 与内存有占用、磁盘不读。

---

## 2. 加载死锁：`title+0x2250F1`

主线程栈：

```
ntdll+0x9d064      NtWaitForSingleObject
KERNELBASE+0x230ce WaitForSingleObjectEx
title+0x56a0d
title+0x225130
title+0x2431614
```

死等点在 `title+0x2250E0` 的小 helper：

```
83 EC 28              sub  esp, 28
E8 F7 6A BA 04        call ...
48 85 C0              test rax, rax
74 14                 je   ...
48 8B 00              mov  rax, [rax]
BA FF FF FF FF        mov  edx, 0FFFFFFFFh    <-- title+0x2250F1（INFINITE）
48 8B 08              mov  rcx, [rax]
48 83 C4 28           add  rsp, 28
E9 0E 00 00 00        jmp  title+0x225110
90                    nop
48 83 C4 28           add  rsp, 28
C3                    ret
```

`title+0x225110` 的等待封装：`cmp edx,0FFFFFFFFh` → 是则真无限等待，否则按毫秒超时。

### 绕过

进程内改 5 字节（不改文件）：

```
title+0x2250F1 : BA FF FF FF FF  ->  BA 2C 01 00 00   (300 ms)
```

| 参数 | 海报阶段 | 进入世界 | 帧时间 |
|---|---|---|---|
| `FFFFFFFF`（原值） | 无限停留 | 永不 | 33 ms |
| `2000` ms | 193 s 仍 8 draws | 否 | — |
| `500` ms | 正常 | +145 s | 509 ms |
| `300` ms | 正常 | +146 s | 311 ms |

帧时间恒等于所设超时，说明它是**每帧**的完成关卡。另需常驻补丁器处理 `title+0x4DCBC52` 的 `int3`（`0x80000003`），否则约 86 秒必崩。

---

## 3. 能进世界，但画面全黑

- 窗口标题变为 `3 fps 310 ms/frame 3300~3700 draws/frame`，进程活、携 13~14 GB 提交内存。
- 层自带抓帧（`VICTORY_CAPTURE` + `VICTORY_DUMP_TARGETS=1`）：加载期帧是正常美术图（1027 KB），世界首帧整屏 `#1e1e2f` 纯色。
- 世界帧 ops（`frame-3422-ops.txt`，9.1 MB / 34027 行）：`mesh 3172`、`indirect(kind 10) 3010`、`dispatch 777`、`DRAW 18`、`copy 14`、`3840x2160` 出现 0 次。
- 目标纹理 `0x1d093208600`（f28 2560x1440）一帧内被引用 **1993 次**（均为 MRT 写入），导出仍为**纯品红 `#8000FF`**；同帧 MRT 组全部 stddev 0.0。
- 深度 `0x1cfa2120f00`（D32 2560x1440）像素几乎全为 R≈254（≈1.0 远平面）→ **一个像素都没光栅化**。

即：命令记了、管线也绑了，但没有几何落地。

---

## 4. 已排除的方向

| 方向 | 结果 |
|---|---|
| 显卡驱动 566.36 → 621.40 | 不打补丁仍停海报；打补丁能进世界仍全黑 |
| D3D12 运行时 1.614.1 → 1.620.2 | 同上 |
| `--console series-x` | 621.40 下能进世界（3456 draws），同样全黑 |
| 深度清屏值（`VICTORY_DEPTH_ZERO`） | 无变化，进世界反而更慢 |
| 深度比较函数 / 视口 / 剪裁 | 均正确（`func 7`，`[0 0 2560 1440]`） |
| `VICTORY_QUEUE_WAIT=0` | 86 秒崩 `0x80000003` |
| `VICTORY_GPU_RO_SKIP=0`（关掉每帧 1104 MB 的只读区写入剪枝） | 仍纯色 |
| `VICTORY_HW_RT=1`（实验性硬件光追） | 能进世界，帧时间 2.9~7.5 s，仍纯色 |
| 自写 fence 释放守护线程（`VICTORY_FENCE_RELEASE_MS`） | 守护线程正常跑，加载与画面均无变化 |
| 盲扫 783 处 `BA FF FF FF FF` 全改 | 43 秒崩 |

---

## 5. 关键结构事实

- 主线程等的句柄 `0x43C`：类型 **Thread**（等一个工作线程退出）。
- 12 个工作线程等句柄 `0x1834`：类型 **Semaphore**，无名字，`GrantedAccess 0x100002`，`HandleCount 2`。
- 层源码除 `fence.rs` 外没有任何 `CreateSemaphore`，所以该信号量由标题自建，唯一释放者是 `fence::set_event()`。
- 层 `fence::block_until` 有 `FORCE_AFTER = 250 ms`，但日志中 `blocking fence wait not met` / `is still waiting` / `gave up` 均 **0 命中**。
- 世界帧统计：`3328 draws/frame, dropped 96 draws or dispatches (0 being made) and 516 indirect (514 ... ray-tracing passes without the structure builder)`。

---

## 6. 工具

- `tools/wrapfix4.cs` —— 常驻 `int3` 补丁器（`title+0x4DCBC52`）。
- `tools/bytepatch.cs` —— 进程内存字节改写/校验。
- `tools/play-fixed.ps1` / `.cmd` —— 一键启动：起补丁器 → 起层 → 25 s 后打 300 ms 补丁。
- `patches/fence-release-watchdog.md` —— 新增的 fence 守护线程（默认关）。

---

## 7. 结论

1. **加载死锁已被彻底定位**，300 ms 补丁可稳定进世界。这是一条可靠的绕过方案。
2. **世界黑屏与加载无关**，也与驱动、运行时、档位、深度、只读剪枝、fence 信号延迟无关；它发生在世界帧的命令提交/写入落地层，目前证据指向“间接绘制参数为空 → 0 组 → 无几何”。
3. 层文档中能出世界的参考机全为 **Win11**，`Series S` 标注“世界未验证”。Win10 与参考机仍存在系统差异，但本报告已证明仅对齐驱动不够。

欢迎有 Win11 环境的人用同一套工具做 A/B：若 Win11 下同样黑，则确定是层侧缺陷。

---

仅供参考，请自行确保对所运行内容拥有合法授权。
