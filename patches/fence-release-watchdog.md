# fence 释放守护线程（默认关闭）

源码：`crates/victory-gpu/src/fence.rs`

## 改动

1. `waiters` 从 `Vec<(u64, usize)>` 改为 `Vec<Waiter>`，`Waiter { value, event, since: Instant }`。
2. 新增守护线程（首次 `create` 时 armed），每 20 ms 扫一遍 `LIVE`，把超过 `VICTORY_FENCE_RELEASE_MS` 的等待者 `set_event()` 释放并移除；`VICTORY_FENCE_RELEASE_VALUE=1` 时连同 fence 值一起推进。
3. 锁序与 `written()` 一致（`LIVE` → `waiters`），避免与 `Drop` 竞争。

## 结果

守护线程正常 armed（日志 `fence release watchdog armed`），但**不能解锁加载**：加载卡点并非 fence 等待者，而是一个标题自建的匿名信号量（`0x100002`，两个引用）。世界阶段仍为纯色。

留档原因：它证明了“信号迟到”不是黑屏的原因，避免后人重复这条路。
