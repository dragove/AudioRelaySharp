// A deterministic Linux test double for the C ABI used by CoreAudioBackend.
// Written without Apple headers. No microphone, speaker, driver or network access.
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <unistd.h>
#include <pthread.h>
#include <stdlib.h>

typedef uint32_t u32;
typedef struct { u32 selector, scope, element; } Address;
typedef struct { double rate; u32 format, flags, packetBytes, frames, frameBytes, channels, bits, reserved; } Format;
typedef struct { u32 channels, bytes; float *data; } Buffer;
typedef struct { u32 count; Buffer buffer; } List;
typedef struct { int (*render)(void *, u32 *, void *, u32, u32, List *); void *context; } Callback;
typedef struct { u32 input, output, device; Format format; Callback callback; } Unit;
_Static_assert(sizeof(Format) == 40 && sizeof(List) == 24 && sizeof(Callback) == 16, "64-bit ABI");

// U = audio unit, T = tap, A = aggregate, I = initialize, S = start.
// Lowercase records the corresponding stop or release call.
static char events[128];
static int failure, silent;
static Unit *live;
static int record(char event) {
    size_t n = strlen(events);
    if (n >= sizeof(events)-1) abort();
    events[n] = event;
    return failure == event ? -999 : 0;
}
void probe_reset(int fail) { memset(events, 0, sizeof(events)); failure = fail; silent = 0; }
void probe_silence(void) { silent = 1; }
const char *probe_events(void) { return events; }

int AudioObjectGetPropertyDataSize(u32 obj, Address *key, u32 size, void *q, u32 *bytes) {
    switch (key->selector) {
        case 0x64657623: *bytes = 8; return 0;
        case 0x73746d23: *bytes = 4; return failure == 'o' && key->scope == 0x696e7074 ? -1 : 0;
        default: return -1;
    }
}
int AudioObjectGetPropertyData(u32 obj, Address *key, u32 size, int *pid, u32 *bytes, void *out) {
    switch (key->selector) {
        case 0x64657623: ((u32*)out)[0] = 8; ((u32*)out)[1] = 11; return 0;
        case 0x75696420: *(char**)out = obj == 8 ? "Headset UID" : "org.audiorelaysharp.tap.x"; return 0;
        case 0x6c6e616d: *(char**)out = "耳机"; return 0;
        case 0x74756964: *(char**)out = "Test tap"; return obj == 10 ? 0 : -1;
        case 0x69643270: *(u32*)out = 42; return size == 4 && *pid == getpid() ? 0 : -1;
        case 0x64496e20: case 0x644f7574: *(u32*)out = 8; return 0;
        case 0x6c69766e: *(u32*)out = failure != 'x'; return 0;
        default: return -1;
    }
}
unsigned char CFStringGetCString(char *str, char *text, long size, u32 encoding) {
    return encoding == 0x08000100 && snprintf(text, size, "%s", str) < size;
}
void CFRelease(void *p) {}
void *objc_getClass(char *cls) { return (void *)1; }
void *sel_registerName(char *sel) { return (void *)1; }
void *objc_msgSend(void *obj, void *sel, ...) { return (void *)1; }
void objc_release(void *p) {}
void *objc_autoreleasePoolPush(void) { return (void *)1; }
void objc_autoreleasePoolPop(void *p) {}
int AudioHardwareCreateProcessTap(void *desc, u32 *tap) { *tap = 10; return record('T'); }
int AudioHardwareDestroyProcessTap(u32 tap) { return record('t'); }
int AudioHardwareCreateAggregateDevice(void *dict, u32 *agg) { *agg = 11; return record('A'); }
int AudioHardwareDestroyAggregateDevice(u32 agg) { return record('a'); }

void *AudioComponentFindNext(void *prev, u32 *desc) {
    return desc[0] == 0x61756f75 && desc[1] == 0x6168616c && desc[2] == 0x6170706c ? (void *)1 : NULL;
}
int AudioComponentInstanceNew(void *component, Unit **u) {
    *u = calloc(1, sizeof(Unit));
    (*u)->output = 1;
    return record('U');
}
int AudioUnitSetProperty(Unit *u, u32 key, u32 scope, u32 bus, void *data, u32 bytes) {
    switch (key) {
        case 2003:
            if (scope == 1 && bus == 1) u->input = *(u32*)data;
            else if (scope == 2 && bus == 0) u->output = *(u32*)data;
            else return -1;
            return 0;
        case 2000:
            u->device = *(u32*)data;
            return u->device == (u->input ? 11 : 8) && u->input != u->output && !scope && !bus ? 0 : -1;
        case 8:
            if (bytes != sizeof(Format) || scope != (u->input ? 2 : 1) || bus != u->input) return -1;
            u->format = *(Format*)data;
            return u->format.flags == 9 && u->format.frameBytes == 8 && u->format.channels == 2 ? 0 : -1;
        case 23: case 2005:
            if (bytes != sizeof(Callback) || bus || key != (u->input ? 2005 : 23) || scope != u->output) return -1;
            u->callback = *(Callback*)data;
            return 0;
        default: return -1;
    }
}
int AudioUnitGetProperty(Unit *u, u32 key, u32 scope, u32 bus, void *data, u32 *bytes) {
    if (key == 14) { *(u32*)data = 4096; return 0; }
    if (key != 8 || *bytes != sizeof(Format) || scope != (u->input ? 1 : 2) || bus != u->input) return -1;
    *(Format*)data = (Format){.rate=48000,.channels=2};
    return 0;
}
int AudioUnitInitialize(Unit *u) { return record('I'); }
int AudioOutputUnitStart(Unit *u) { live = u; return record('S'); }
int AudioOutputUnitStop(Unit *u) { return record('s'); }
int AudioUnitUninitialize(Unit *u) { return record('i'); }
int AudioComponentInstanceDispose(Unit *u) { live = NULL; free(u); return record('u'); }
int AudioUnitRender(Unit *u, u32 *flags, void *time, u32 bus, u32 frames, List *list) {
    if (!u->input || bus != 1 || list->count != 1 || list->buffer.channels != 2 ||
        list->buffer.bytes != frames * 8) return -1;
    if (silent) { *flags |= 1u << 4; return 0; }
    for (u32 i=0; i<frames*2; ++i) list->buffer.data[i] = (i & 1) ? -.25f : .5f;
    return 0;
}
static void *transfer(void *arg) {
    float samples[480] = {0};
    List list = {1, {2, sizeof(samples), samples}};
    u32 flags = 0;
    int result = live->callback.render(live->callback.context, &flags, NULL, live->input, 240,
                                       live->input ? NULL : &list);
    if (!result && live->output && (samples[0] != .5f || samples[479] != -.25f)) result = -2;
    return (void *)(intptr_t)result;
}
int probe_render(void) {
    pthread_t thread;
    void *result = NULL;
    if (!live || pthread_create(&thread, NULL, transfer, NULL) || pthread_join(thread, &result)) return -3;
    return (int)(intptr_t)result;
}
