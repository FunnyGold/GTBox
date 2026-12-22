// GTBox Godot 原生桥 POC：自有共享内存布局（仅本实验注入器与自研 DLL 之间使用）。
// 单写入者/单读取者为主的无锁有界 MPMC 环形槽：游戏线程只做 CAS 占位 + memcpy + 发布 seq，
// 不打开文件、不等待消费；消费端（注入器进程）自主轮询并写 JSONL。布局只属于 GTBox。
#pragma once
#include <windows.h>
#include <stdint.h>

static constexpr uint32_t GTBOX_SHM_MAGIC = 0x33425447u; // 'GTB3'
static constexpr uint32_t GTBOX_SHM_VERSION = 3u; // M12: map64+header32KiB；version2(8槽/4KiB)不兼容，fail-closed
static constexpr uint32_t GTBOX_SHM_SIZE = 1024u * 1024u;
static constexpr uint32_t GTBOX_SHM_HEADER_SIZE = 32768u;
static constexpr uint32_t GTBOX_RING_SLOTS = 1024u;
static constexpr uint32_t GTBOX_SLOT_TEXT_MAX = 512u;
static constexpr uint32_t GTBOX_MAP_MAX = 64u; // 64*400B=25600B fits in32KiB header; project_to_map.py reads this as single source
static constexpr uint32_t GTBOX_MAP_FROM_MAX = 128u;
static constexpr uint32_t GTBOX_MAP_TO_MAX = 256u;

static constexpr uint32_t GTBOX_EV_CAPTURED = 1u;
static constexpr uint32_t GTBOX_EV_APPLIED = 2u;
static constexpr uint32_t GTBOX_NO_MAP = 0xFFFFFFFFu;

struct alignas(64) GtSlot {
    volatile LONG64 seq;     // 初始=槽号；生产者发布 pos+1；消费者释放 pos+SLOTS
    uint32_t type;           // GTBOX_EV_*
    uint32_t length;         // UTF-8 字节数（不含 NUL）
    uint64_t tick_ms;
    uint32_t pid;
    uint32_t tid;
    uint32_t map_index;      // APPLIED 时有效，否则 GTBOX_NO_MAP
    uint32_t flags;
    uint64_t object;         // Label 实例（this）
    uint64_t arg_object;     // 原始 String 对象地址
    char text[GTBOX_SLOT_TEXT_MAX];
    char pad[8];             // 显式补齐到 576 字节，便于跨编译器 ABI 复核
};
static_assert(sizeof(GtSlot) == 576, "GtSlot layout changed");

struct GtMapping {
    uint32_t enabled;
    uint32_t from_len;
    uint32_t to_len;
    uint32_t reserved;
    char from[GTBOX_MAP_FROM_MAX]; // UTF-8，NUL 结尾
    char to[GTBOX_MAP_TO_MAX];     // UTF-8，NUL 结尾
};
static_assert(sizeof(GtMapping) == 400, "GtMapping layout changed");

struct alignas(64) GtRingHeader {
    uint32_t magic;
    uint32_t version;
    uint32_t slot_count;
    uint32_t header_size;
    volatile LONG64 head;             // 消费者已消费到（由注入器单写）
    volatile LONG64 tail;             // 生产者已认领到（CAS 递增）
    volatile LONG64 produced_captured;
    volatile LONG64 produced_applied;
    volatile LONG64 dropped_full;
    volatile LONG translate_enabled;
    volatile LONG target_pid;
    volatile LONG64 map_generation;   // 偶数稳定、奇数写入中；宿主单写者，DLL读者做 seqlock 快照
    volatile LONG64 qpc_total;        // Hook 关键路径（捕获/映射/发布，不含原函数）QPC ticks 总和
    volatile LONG64 qpc_max;
    volatile LONG64 qpc_samples;
    uint32_t map_count;
    uint32_t reserved0;
    GtMapping maps[GTBOX_MAP_MAX];
    uint8_t reserved[GTBOX_SHM_HEADER_SIZE - 104 - GTBOX_MAP_MAX * sizeof(GtMapping)];
};
static_assert(sizeof(GtRingHeader) <= GTBOX_SHM_HEADER_SIZE, "GtRingHeader too large");
static_assert(uint64_t(GTBOX_SHM_HEADER_SIZE) + uint64_t(GTBOX_RING_SLOTS) * sizeof(GtSlot) <= GTBOX_SHM_SIZE, "slots exceed shm");

static inline GtSlot* gtbox_slots(GtRingHeader* h) {
    return reinterpret_cast<GtSlot*>(reinterpret_cast<uint8_t*>(h) + GTBOX_SHM_HEADER_SIZE);
}

static inline const GtSlot* gtbox_slots(const GtRingHeader* h) {
    return reinterpret_cast<const GtSlot*>(reinterpret_cast<const uint8_t*>(h) + GTBOX_SHM_HEADER_SIZE);
}

static inline LONG64 gtbox_atomic_load64(volatile LONG64* p) {
    return InterlockedCompareExchange64(p, 0, 0);
}
static inline LONG gtbox_atomic_load32(volatile LONG* p) {
    return InterlockedCompareExchange(p, 0, 0);
}
