/*
 * Martian Gothic: Unification - HD Patch native shim (d3drm.dll)
 *
 * Supports BOTH:
 *   - Retail 1.0 (2000-04-15, DE/EN, 483,328 bytes)
 *   - Official Patch 2.0 / 3.0 (2000-08-16, 487,424 bytes)
 *
 * Features:
 *   1. Exports D3DRMMatrixFromQuaternion (exact Microsoft/Wine D3DRM convention).
 *   2. ADPCM Win9x registry check bypass (no admin rights required).
 *   3. Unlimited terminal saves (optional).
 *   4. DirectInput 7 background cooperative level & non-fatal joystick Acquire + background key zeroing.
 *   5. Original 160-line backbuffer overflow fix (lPitch * 640 -> lPitch * 480; supersedes WinXP/3.0 Fixer.exe).
 *   6. Native OOTB Xbox (XInput) and DualShock 4 / DualSense (HID) controller support, selectable character-switch
 *      layout, optional Modern camera-relative movement (via live D3D View Matrix).
 *   7. Optional Free Save entry ("SPIELSTAND SPEICHERN" / "SAVE GAME") in the in-game pause menu.
 *   8. Clean process exit right after "Cleanup complete" (prevents lingering background process).
 *   9. Uncut: red blood also with German language (the German release switches to green blood).
 *  10. Quicksave (F5) / Quickload (F9) with an exclusive save (saves\MGSAVEQUICK), also on the load page.
 *  11. Optional cheats from the launcher (Patch 2.0 cheat flags: god mode, no poison, infinite items).
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

/* ---------------- Zero-CRT runtime support ----------------
 * The DLL is linked with -nostdlib, but the compiler may still emit calls to memset/memcpy/memmove
 * for struct copies and zeroing/copy loops (even with -ffreestanding). Providing them here makes
 * the build independent of optimizer decisions. They use rep stos/movs so the compiler cannot
 * turn their bodies back into calls to themselves. */
__attribute__((used)) void *__cdecl memset(void *dst, int c, size_t n)
{
    void *d = dst;
    __asm__ __volatile__("rep stosb" : "+D"(d), "+c"(n) : "a"(c) : "memory");
    return dst;
}

__attribute__((used)) void *__cdecl memcpy(void *dst, const void *src, size_t n)
{
    void *d = dst;
    __asm__ __volatile__("rep movsb" : "+D"(d), "+S"(src), "+c"(n) : : "memory");
    return dst;
}

__attribute__((used)) void *__cdecl memmove(void *dst, const void *src, size_t n)
{
    if ((const unsigned char *)dst <= (const unsigned char *)src ||
        (const unsigned char *)dst >= (const unsigned char *)src + n)
        return memcpy(dst, src, n);
    void *d = (unsigned char *)dst + n - 1;
    const void *s = (const unsigned char *)src + n - 1;
    __asm__ __volatile__("std\n\trep movsb\n\tcld" : "+D"(d), "+S"(s), "+c"(n) : : "memory");
    return dst;
}

typedef float D3DVALUE;
typedef D3DVALUE D3DRMMATRIX4D[4][4];

typedef struct _D3DVECTOR {
    D3DVALUE x, y, z;
} D3DVECTOR;

typedef struct _D3DRMQUATERNION {
    D3DVALUE s;
    D3DVECTOR v;
} D3DRMQUATERNION;

__declspec(dllexport) void __stdcall D3DRMMatrixFromQuaternion(D3DRMMATRIX4D m, const D3DRMQUATERNION *q)
{
    if (!m || !q) return;
    float w = q->s;
    float x = q->v.x;
    float y = q->v.y;
    float z = q->v.z;

    float xx = x * x, yy = y * y, zz = z * z;
    float xy = x * y, xz = x * z, yz = y * z;
    float xw = x * w, yw = y * w, zw = z * w;

    m[0][0] = 1.0f - 2.0f * (yy + zz);
    m[0][1] = 2.0f * (xy - zw);
    m[0][2] = 2.0f * (xz + yw);
    m[0][3] = 0.0f;

    m[1][0] = 2.0f * (xy + zw);
    m[1][1] = 1.0f - 2.0f * (xx + zz);
    m[1][2] = 2.0f * (yz - xw);
    m[1][3] = 0.0f;

    m[2][0] = 2.0f * (xz - yw);
    m[2][1] = 2.0f * (yz + xw);
    m[2][2] = 1.0f - 2.0f * (xx + yy);
    m[2][3] = 0.0f;

    m[3][0] = 0.0f;
    m[3][1] = 0.0f;
    m[3][2] = 0.0f;
    m[3][3] = 1.0f;
}

/* ---------------- Per-build verified address table ---------------- */
typedef struct _BuildAddrs {
    /* Code patch / hook sites */
    unsigned int adpcmCheck;
    unsigned int saveDec;
    unsigned int diJoyCoop;
    unsigned int diKbCoop;
    unsigned int diJoyAcqBranch;
    unsigned int backbufClr1;
    unsigned int backbufClr2;
    unsigned int kbPollHook;
    unsigned int menuQuitCall;
    unsigned int menuStrCall;
    unsigned int menuLoadCmp;
    unsigned int menuLoadOrig;
    unsigned int menuNotLoad;
    unsigned int menuActionRet;
    unsigned int cleanupLogCall;

    /* Game functions */
    unsigned int fnAddMenuItem;
    unsigned int fnGetString;
    unsigned int fnSaveGame;
    unsigned int fnScanSaves;
    unsigned int fnGetSaveName;
    unsigned int fnResumeAudio;
    unsigned int fnLog;

    /* Game globals */
    unsigned int gKbPollByte;
    unsigned int gKeysBuf;
    unsigned int gKeyMap;
    unsigned int gGameWnd;
    unsigned int gViewMatrix;
    unsigned int gCamPtr;
    unsigned int gGameState;
    unsigned int gActiveChar;
    unsigned int gLockFlag;
    unsigned int gPlayFlag;
    unsigned int gCharBase;
    unsigned int gMenuState;
    unsigned int gMenuInGame;
    unsigned int gSaveCount;
    unsigned int gMenuCount;
    unsigned int gMenuItems;
    unsigned int gSpriteTable;

    /* Uncut: "cmp cl,'g'; jne" that selects green blood (mesh\gblood) for the German language */
    unsigned int bloodLangCmp;

    /* Cheat flags set by the official Patch 2.0 cheat codes (0 = build has no cheats, e.g. Retail 1.0).
     * Reset by the game on every new game / load (0x410A41), so they are re-applied each frame. */
    unsigned int gCheatInfItems;   /* IFEELUNUSUAL:   item/ammo consumption ignored (0x4079B0) */
    unsigned int gCheatGodMode;    /* YOULOOKINATME:  health forced to 100 (0x44AF41) */
    unsigned int gCheatNoPoison;   /* QUICKSUCKITOUT: poison routine skipped (0x447056 ff.) */
} BuildAddrs;

static const BuildAddrs g_v10 = {
    0x00430D20, 0x0040FBAD, 0x0041FF21, 0x0041FD6A, 0x0041FD4F,
    0x00423445, 0x00423498, 0x004203D4, 0x00408122, 0x00408919,
    0x004086E0, 0x004086E8, 0x0040879B, 0x0040893D, 0x004237F1,

    0x0040ACF0, 0x00422FF0, 0x0040AEC0, 0x00422030, 0x004220E0, 0x0041E360, 0x00421D00,

    0x004772BC, 0x00477154, 0x004772F0, 0x004772EC, 0x00477CE4,
    0x0074AD64, 0x005BC034, 0x005BBF90, 0x005BBFC4, 0x005BBFC5,
    0x005BC06C, 0x00751870, 0x00751871, 0x00751872, 0x0047193C, 0x00757960, 0x005E7190,

    0x00410181,

    0, 0, 0
};

static const BuildAddrs g_v30 = {
    0x00432250, 0x004101ED, 0x00421241, 0x0042108A, 0x0042106F,
    0x00424985, 0x004249D8, 0x004216D4, 0x004084C2, 0x00408CB9,
    0x00408A80, 0x00408A88, 0x00408B3B, 0x00408CDD, 0x00424D30,

    0x0040B100, 0x00424530, 0x0040B2D0, 0x00423550, 0x00423600, 0x0041F680, 0x00423210,

    0x0047828C, 0x00478124, 0x004782C0, 0x004782BC, 0x00478CB4,
    0x0074BD34, 0x005BD004, 0x005BCF60, 0x005BCF94, 0x005BCF95,
    0x005BD03C, 0x00752850, 0x00752851, 0x00752852, 0x0047290C, 0x00758940, 0x005E8160,

    0x004107B2,

    0x0074C09A, 0x0074C09B, 0x0074C09C
};

__attribute__((used)) const BuildAddrs *g_a = NULL;
__attribute__((used)) unsigned int g_kb_poll_byte_addr = 0;
__attribute__((used)) unsigned int g_menu_load_orig_addr = 0;
__attribute__((used)) unsigned int g_menu_not_load_addr = 0;
__attribute__((used)) unsigned int g_menu_ret_addr = 0;

/* ---------------- Config ---------------- */
static int g_controller_enabled = 1;
static int g_deadzone_pct = 20;
static int g_modern_pad = 1;       /* camera-relative movement for gamepad */
static int g_modern_kb = 0;        /* camera-relative movement for keyboard (original: tank controls) */
static int g_hold_to_aim = 1;
static int g_skip_intro = 0;
static int g_free_save = 1;
static int g_char_swap_select = 0;  /* 0 = LB/RB switch character, 1 = View/Share switches, Y opens inventory */
static int g_is_german = 1;
static int g_submenu_mode = 0;      /* 0 = normal menu, 1 = save slots page, 2 = load slots page */
static int g_submenu_esc_held = 0;
static int g_want_ready = 0;        /* pad wants combat mode (weapon out): LT held, or toggled with LT */
static int g_ready_by_pad = 0;      /* the pad drew the weapon, so the pad may put it away again */
static int g_lt_prev = 0;
static int g_b_prev = 0;
static int g_kick_frames = 0;       /* > 0: a kick was asked for with B and is still pending */
static int g_aim_down = 0;          /* right stick held down in the stance (with hysteresis) */
static int g_turn_tick = 0;         /* frame counter for the slow right-stick turn */
static int g_turn_acc = 0;          /* right-stick turn share while walking with the weapon (1000 = one frame) */
static int g_intro_done = 0;
static int g_intro_tick = 0;
static char g_game_dir[MAX_PATH];

typedef struct _MenuItem24 {
    unsigned short x;
    unsigned short y;
    unsigned int   unk4;
    unsigned int   unk8;
    unsigned char  action;
    unsigned char  padD;
    unsigned short strId;
    unsigned short unk10;
    unsigned short unk12;
    unsigned int   unk14;
} MenuItem24;
_Static_assert(sizeof(MenuItem24) == 24, "MenuItem24 must match the game's 24-byte menu item layout");

static unsigned char g_saved_menu_count = 0;
static unsigned int  g_saved_menu_sel = 0;
static MenuItem24    g_saved_menu_items[6];

#define FREE_SAVE_ACTION  0x32
#define ACT_SAVE_SLOT1    0x33
#define ACT_SAVE_SLOT2    0x34
#define ACT_SAVE_SLOT3    0x35
#define ACT_SLOT_BACK     0x36
#define ACT_LOAD_SLOT1    0x37
#define ACT_LOAD_SLOT2    0x38
#define ACT_LOAD_SLOT3    0x39
#define ACT_LOAD_MORE     0x3A

#define FREE_SAVE_STRID   0x7FFF
#define STRID_SLOT1       0x7FF1
#define STRID_SLOT2       0x7FF2
#define STRID_SLOT3       0x7FF3
#define STRID_BACK        0x7FF4
#define STRID_MORE        0x7FF5
#define STRID_QUICK       0x7FF6
#define ACT_LOAD_QUICK    0x3B

/* Quicksave: own exclusive save "QUICK" (file saves\MGSAVEQUICK), F5 = save, F9 = load */
#define QUICK_SAVE_NAME   "QUICK"
#define QUICK_SAVE_FILE   "MGSAVEQUICK"
#define DIK_F5_KEY        0x3F
#define DIK_F9_KEY        0x43
static int g_quicksave = 1;
static int g_quick_pending = 0;     /* 0 = none, 1 = save, 2 = load (waiting for the pause menu) */
static int g_quick_wait = 0;        /* frames since the request (timeout) */
static int g_f5_held = 0, g_f9_held = 0;

static volatile int g_menu_built = 0;   /* set by HookAfterAddQuit whenever the game builds a menu */
static int g_menu_hooks = 0;            /* pause-menu hooks installed */

static int g_cheat_god = 0, g_cheat_poison = 0, g_cheat_items = 0;

static void ExitSlotSubmenu(void);
static void QuickTick(unsigned char *keys, int inGameplay);
static int  QuickFileExists(void);
static void CheatTick(int inGameplay);

/* ---------------- Zero-CRT fast math for Modern Movement ---------------- */
static float my_sqrtf(float x)
{
    if (x <= 0.0f) return 0.0f;
    float r = x;
    for (int i = 0; i < 8; i++) r = 0.5f * (r + x / r);
    return r;
}

static float my_atanf(float z)
{
    float z2 = z * z;
    return z * (0.9998660f + z2 * (-0.3302995f + z2 * (0.1801410f + z2 * (-0.0851330f + z2 * 0.0208351f))));
}

static float my_atan2f(float y, float x)
{
    const float PI = 3.14159265f;
    const float HALF_PI = 1.57079633f;
    if (x == 0.0f) return (y > 0.0f) ? HALF_PI : (y < 0.0f ? -HALF_PI : 0.0f);
    float ay = y < 0.0f ? -y : y;
    float ax = x < 0.0f ? -x : x;
    float a;
    if (ax >= ay) {
        a = my_atanf(y / x);
        if (x < 0.0f) a += (y >= 0.0f) ? PI : -PI;
    } else {
        a = my_atanf(x / y);
        a = (y > 0.0f ? HALF_PI : -HALF_PI) - a;
    }
    return a;
}

static float wrap_angle(float a)
{
    const float PI = 3.14159265f;
    const float TWO_PI = 6.28318530f;
    /* Guard against garbage (NaN/Inf/huge) values read from game memory: the loops below would never end. */
    if (!(a > -1000.0f && a < 1000.0f)) return 0.0f;
    while (a >  PI) a -= TWO_PI;
    while (a < -PI) a += TWO_PI;
    return a;
}

/* Camera-cut hold state (RE1 HD style) */
static void *g_last_cam_ptr = NULL;
static float g_lock_fwd_x = 0.0f, g_lock_fwd_z = 1.0f;
static float g_lock_rgt_x = -1.0f, g_lock_rgt_z = 0.0f;
static float g_lock_stick_angle = 0.0f;
static int   g_cam_locked = 0;
static int   g_b_was_menu_back = 0;
static int   g_focused_once = 0;

/* ---------------- Patch helpers ---------------- */
static int MatchBytes(unsigned int addr, const unsigned char *expected, SIZE_T len)
{
    const unsigned char *dst = (const unsigned char *)(UINT_PTR)addr;
    for (SIZE_T i = 0; i < len; i++)
        if (dst[i] != expected[i]) return 0;
    return 1;
}

static void PatchBytes(unsigned int addr, const unsigned char *expected, const unsigned char *patch, SIZE_T len)
{
    unsigned char *dst = (unsigned char *)(UINT_PTR)addr;
    if (expected && !MatchBytes(addr, expected, len)) return;
    DWORD oldProt = 0;
    if (VirtualProtect(dst, len, PAGE_EXECUTE_READWRITE, &oldProt)) {
        for (SIZE_T i = 0; i < len; i++) dst[i] = patch[i];
        VirtualProtect(dst, len, oldProt, &oldProt);
        FlushInstructionCache(GetCurrentProcess(), dst, len);
    }
}

/* True if addr holds "call rel32" to the given absolute target (verifies a hook site before patching). */
static int IsCallTo(unsigned int addr, unsigned int target)
{
    const unsigned char *p = (const unsigned char *)(UINT_PTR)addr;
    if (p[0] != 0xE8) return 0;
    int rel = (int)((unsigned int)p[1] | ((unsigned int)p[2] << 8) | ((unsigned int)p[3] << 16) | ((unsigned int)p[4] << 24));
    return addr + 5 + (unsigned int)rel == target;
}

static void WriteCallOrJmp(unsigned int addr, unsigned char opcode, void *target)
{
    unsigned char buf[5];
    buf[0] = opcode;
    int rel = (int)((UINT_PTR)target - (UINT_PTR)(addr + 5));
    buf[1] = (unsigned char)(rel & 0xFF);
    buf[2] = (unsigned char)((rel >> 8) & 0xFF);
    buf[3] = (unsigned char)((rel >> 16) & 0xFF);
    buf[4] = (unsigned char)((rel >> 24) & 0xFF);
    PatchBytes(addr, NULL, buf, 5);
}

/* ---------------- Native OOTB XInput Controller + Modern Movement ---------------- */
typedef struct _XINPUT_GAMEPAD {
    WORD  wButtons;
    BYTE  bLeftTrigger;
    BYTE  bRightTrigger;
    SHORT sThumbLX;
    SHORT sThumbLY;
    SHORT sThumbRX;
    SHORT sThumbRY;
} XINPUT_GAMEPAD;

typedef struct _XINPUT_STATE {
    DWORD dwPacketNumber;
    XINPUT_GAMEPAD Gamepad;
} XINPUT_STATE;

typedef DWORD (WINAPI *PFN_XInputGetState)(DWORD, XINPUT_STATE *);
static PFN_XInputGetState g_xinput_get = NULL;
static int g_xinput_init = 0;
static int g_xconnected[4] = { 0, 0, 0, 0 };
static int g_xretry = 59;

static void EnsureXInput(void)
{
    if (g_xinput_init) return;
    g_xinput_init = 1;
    HMODULE m = LoadLibraryA("xinput1_4.dll");
    if (!m) m = LoadLibraryA("xinput9_1_0.dll");
    if (m) g_xinput_get = (PFN_XInputGetState)GetProcAddress(m, "XInputGetState");
}

/* ---------------- Native PlayStation (DS4 / DualSense) HID Reader ---------------- */
static volatile LONG g_sony_alive = 0;
static volatile WORD g_sony_btns = 0;
static volatile BYTE g_sony_lt = 0, g_sony_rt = 0;
static volatile int  g_sony_lx = 0, g_sony_ly = 0, g_sony_rx = 0, g_sony_ry = 0;
static int g_sony_scan_tick = 119;
static int g_sony_is_ds = 0;
static HANDLE g_sony_handle = INVALID_HANDLE_VALUE;

static int ContainsCI(const char *hay, const char *needle)
{
    for (int i = 0; hay[i]; i++) {
        int j = 0;
        while (needle[j]) {
            char a = hay[i + j], b = needle[j];
            if (!a) return 0;
            if (a >= 'A' && a <= 'Z') a += 32;
            if (b >= 'A' && b <= 'Z') b += 32;
            if (a != b) break;
            j++;
        }
        if (!needle[j]) return 1;
    }
    return 0;
}

static int SonyAxis(BYTE v, int invert)
{
    int x = (int)v * 257 - 32768;
    if (invert) x = -1 - x;
    return x;
}

static DWORD WINAPI SonyReadThread(LPVOID param)
{
    (void)param;
    BYTE buf[128];
    static const WORD hatBits[8] = {
        0x0001, 0x0001 | 0x0008, 0x0008, 0x0002 | 0x0008,
        0x0002, 0x0002 | 0x0004, 0x0004, 0x0001 | 0x0004
    };
    while (g_sony_alive && g_sony_handle != INVALID_HANDLE_VALUE) {
        DWORD got = 0;
        if (!ReadFile(g_sony_handle, buf, sizeof(buf), &got, NULL) || got < 10) {
            break;
        }
        int d = -1, dsLayout = 0;
        if (buf[0] == 0x01 && (got >= 64 || !g_sony_is_ds)) { d = 1; dsLayout = g_sony_is_ds; }
        else if (buf[0] == 0x01) { d = 1; dsLayout = 0; }
        else if (buf[0] == 0x11 && !g_sony_is_ds && got >= 13) { d = 3; dsLayout = 0; }
        else if (buf[0] == 0x31 && g_sony_is_ds && got >= 12) { d = 2; dsLayout = 1; }
        if (d < 0 || (DWORD)(d + 9) > got) continue;

        BYTE b1, b2, lt, rt;
        if (dsLayout) { b1 = buf[d + 7]; b2 = buf[d + 8]; lt = buf[d + 4]; rt = buf[d + 5]; }
        else          { b1 = buf[d + 4]; b2 = buf[d + 5]; lt = buf[d + 7]; rt = buf[d + 8]; }

        WORD w = 0;
        int hat = b1 & 0x0F;
        if (hat < 8) w |= hatBits[hat];
        if (b1 & 0x10) w |= 0x4000; /* Square -> X */
        if (b1 & 0x20) w |= 0x1000; /* Cross  -> A */
        if (b1 & 0x40) w |= 0x2000; /* Circle -> B */
        if (b1 & 0x80) w |= 0x8000; /* Tri    -> Y */
        if (b2 & 0x01) w |= 0x0100; /* L1 -> LB */
        if (b2 & 0x02) w |= 0x0200; /* R1 -> RB */
        if (b2 & 0x10) w |= 0x0020; /* Share/Create -> Back */
        if (b2 & 0x20) w |= 0x0010; /* Options -> Start */
        if (b2 & 0x40) w |= 0x0040; /* L3 */
        if (b2 & 0x80) w |= 0x0080; /* R3 */

        g_sony_btns = w;
        g_sony_lt   = lt;
        g_sony_rt   = rt;
        g_sony_lx   = SonyAxis(buf[d + 0], 0);
        g_sony_ly   = SonyAxis(buf[d + 1], 1);
        g_sony_rx   = SonyAxis(buf[d + 2], 0);
        g_sony_ry   = SonyAxis(buf[d + 3], 1);
    }
    if (g_sony_handle != INVALID_HANDLE_VALUE) {
        CloseHandle(g_sony_handle);
        g_sony_handle = INVALID_HANDLE_VALUE;
    }
    g_sony_btns = 0; g_sony_lt = 0; g_sony_rt = 0; g_sony_lx = 0; g_sony_ly = 0; g_sony_rx = 0; g_sony_ry = 0;
    g_sony_alive = 0;
    return 0;
}

static void PollSonyScan(void)
{
    if (g_sony_alive) return;
    if (++g_sony_scan_tick < 120) return;
    g_sony_scan_tick = 0;

    UINT n = 0;
    if (GetRawInputDeviceList(NULL, &n, sizeof(RAWINPUTDEVICELIST)) != 0 || n == 0 || n > 64) return;
    RAWINPUTDEVICELIST list[64];
    if (GetRawInputDeviceList(list, &n, sizeof(RAWINPUTDEVICELIST)) == (UINT)-1) return;

    for (UINT i = 0; i < n; i++) {
        if (list[i].dwType != RIM_TYPEHID) continue;
        char path[260];
        UINT sz = sizeof(path);
        if (GetRawInputDeviceInfoA(list[i].hDevice, RIDI_DEVICENAME, path, &sz) == (UINT)-1) continue;
        if (!ContainsCI(path, "vid_054c")) continue;
        int isDs = ContainsCI(path, "pid_0ce6") || ContainsCI(path, "pid_0df2");
        int isDs4 = ContainsCI(path, "pid_05c4") || ContainsCI(path, "pid_09cc") || ContainsCI(path, "pid_0ba0");
        if (!isDs && !isDs4) continue;

        HANDLE h = CreateFileA(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
                               NULL, OPEN_EXISTING, 0, NULL);
        if (h == INVALID_HANDLE_VALUE) continue;
        g_sony_handle = h;
        g_sony_is_ds  = isDs;
        g_sony_alive  = 1;
        HANDLE th = CreateThread(NULL, 0, SonyReadThread, NULL, 0, NULL);
        if (th) CloseHandle(th);
        else { CloseHandle(h); g_sony_handle = INVALID_HANDLE_VALUE; g_sony_alive = 0; }
        return;
    }
}

static void SetKey(unsigned char *keys, unsigned short code)
{
    if (code < 256) keys[code] |= 0x80;
}

__attribute__((used)) void __stdcall InjectGamepadKeys(void)
{
    if (!g_a) return;

    if (!g_focused_once) {
        HWND gameWnd = *(HWND *)(UINT_PTR)g_a->gGameWnd;
        if (gameWnd && IsWindow(gameWnd)) {
            g_focused_once = 1;
            ShowWindow(gameWnd, SW_SHOW);
            SetForegroundWindow(gameWnd);
            SetFocus(gameWnd);
        }
    }

    if (!g_controller_enabled && !g_modern_pad && !g_modern_kb && !g_skip_intro
        && !g_quicksave && !g_cheat_god && !g_cheat_poison && !g_cheat_items) return;

    /* Only accept keyboard & gamepad input when our game window has foreground focus */
    HWND fg = GetForegroundWindow();
    if (fg) {
        DWORD pid = 0;
        GetWindowThreadProcessId(fg, &pid);
        if (pid != GetCurrentProcessId()) {
            unsigned char *kb = (unsigned char *)(UINT_PTR)g_a->gKeysBuf;
            for (int k = 0; k < 256; k++) kb[k] = 0;
            return;
        }
    }

    WORD btns = 0;
    BYTE lt = 0, rt = 0;
    int lx = 0, ly = 0, rsx = 0, rsy = 0;
    int any = 0;

    if (g_controller_enabled) {
        EnsureXInput();
        if (g_xinput_get) {
            int rescan = (++g_xretry >= 60);
            if (rescan) g_xretry = 0;
            for (DWORD i = 0; i < 4; i++) {
                if (!g_xconnected[i] && !rescan) continue;
                XINPUT_STATE st;
                if (g_xinput_get(i, &st) == 0) {
                    g_xconnected[i] = 1;
                    any = 1;
                    btns |= st.Gamepad.wButtons;
                    if (st.Gamepad.bLeftTrigger > lt) lt = st.Gamepad.bLeftTrigger;
                    if (st.Gamepad.bRightTrigger > rt) rt = st.Gamepad.bRightTrigger;
                    int ax = st.Gamepad.sThumbLX, ay = st.Gamepad.sThumbLY;
                    int magNew = (ax < 0 ? -ax : ax) + (ay < 0 ? -ay : ay);
                    int magCur = (lx < 0 ? -lx : lx) + (ly < 0 ? -ly : ly);
                    if (magNew > magCur) { lx = ax; ly = ay; }
                    int bx = st.Gamepad.sThumbRX, by = st.Gamepad.sThumbRY;
                    int rNew = (bx < 0 ? -bx : bx) + (by < 0 ? -by : by);
                    int rCur = (rsx < 0 ? -rsx : rsx) + (rsy < 0 ? -rsy : rsy);
                    if (rNew > rCur) { rsx = bx; rsy = by; }
                } else {
                    g_xconnected[i] = 0;
                }
            }
        }
        /* Merge PlayStation DualShock 4 / DualSense HID state */
        PollSonyScan();
        if (g_sony_alive) {
            any = 1;
            btns |= g_sony_btns;
            if (g_sony_lt > lt) lt = g_sony_lt;
            if (g_sony_rt > rt) rt = g_sony_rt;
            int ax = g_sony_lx, ay = g_sony_ly;
            int magNew = (ax < 0 ? -ax : ax) + (ay < 0 ? -ay : ay);
            int magCur = (lx < 0 ? -lx : lx) + (ly < 0 ? -ly : ly);
            if (magNew > magCur) { lx = ax; ly = ay; }
            int bx = g_sony_rx, by = g_sony_ry;
            int rNew = (bx < 0 ? -bx : bx) + (by < 0 ? -by : by);
            int rCur = (rsx < 0 ? -rsx : rsx) + (rsy < 0 ? -rsy : rsy);
            if (rNew > rCur) { rsx = bx; rsy = by; }
        }
    }

    unsigned char *keys = (unsigned char *)(UINT_PTR)g_a->gKeysBuf;
    const unsigned short *km = (const unsigned short *)(UINT_PTR)g_a->gKeyMap;
    int dz = (g_deadzone_pct * 32767) / 100;
    if (dz < 2000) dz = 2000;

    int inGameplay = (*(unsigned char *)(UINT_PTR)g_a->gGameState == 0)
                  && (*(unsigned char *)(UINT_PTR)g_a->gLockFlag == 0)
                  && (*(unsigned char *)(UINT_PTR)g_a->gPlayFlag != 0);

    CheatTick(inGameplay);
    QuickTick(keys, inGameplay);

    /* Optional Intro-Skip: pulse Esc until the Title Menu or Gameplay is reached */
    if (!g_intro_done) {
        if (inGameplay || *(unsigned char *)(UINT_PTR)g_a->gMenuCount > 0) {
            g_intro_done = 1;
        } else if (g_skip_intro) {
            if ((g_intro_tick++ & 3) == 0) SetKey(keys, 0x01);
        }
    }

    unsigned char charIdx = *(unsigned char *)(UINT_PTR)g_a->gActiveChar;
    unsigned char st = 0xFF, uSt = 0xFF;
    if (charIdx < 3) {
        unsigned int cAddr = g_a->gCharBase + (unsigned int)charIdx * 0xAC4;
        st  = *(unsigned char *)(UINT_PTR)(cAddr + 0x5A);
        uSt = *(unsigned char *)(UINT_PTR)(cAddr + 0x59);
    }
    /* Game keys (order of the game's own key options, ger_computer.atf):
     *   km[4] Space  "Kampfmodus"           unarmed: kick (0x25); armed: draw (0x07/0x0A -> stance 0x0F);
     *                                       in the stance: put the weapon away (0x09/0x0B/0x30/0x37 -> idle)
     *   km[5] Enter  "Aktion/Schiessen"     idle: use; aiming level: fire; aiming down: raise (0x13/0x2A)
     *   km[6] RCtrl  "Nach unten schiessen" aiming level: lower (0x12/0x29); aiming down: fire
     * Aim poses [char+0x59]: level 0x0F (weapon type 3: 0x08), down 0x14 (type 3: 0x2B). There is no aiming up.
     * Turning in the stance past the upper-body limit switches to 0x17/0x18 (armed turn, back to 0x0F).
     *   km[7] LCtrl  "Rennen/Treten"        with forward: run (0x06); in the stance: kick (0x26/0x27/0x2C/0x2D)
     * Space/Enter are only read in the idle states 0x00/0x33/0x34 and in the stance 0x0F, never while
     * walking. Input flags are level triggered (cleared every frame at 0x421D40). Details: docs/NOTES.md. */
    unsigned char wpn = 0;
    if (charIdx < 3) wpn = *(unsigned char *)(UINT_PTR)(g_a->gCharBase + (unsigned int)charIdx * 0xAC4 + 0x77);
    int inStance  = (st == 0x0F);
    int poseReady = inStance && (uSt == 0x0F || uSt == 0x08 || uSt == 0x14 || uSt == 0x2B);
    int idleLike  = (st == 0x00 || st == 0x33 || st == 0x34);
    int walkArmed = (st == 0x0D || st == 0x0E);                    /* walking forward/back with the weapon */
    int aimState  = inStance || st == 0x17 || st == 0x18 || walkArmed; /* states that read fire/lower/raise */
    int poseLevel = aimState && (uSt == 0x0F || uSt == 0x08);
    int poseDown  = aimState && (uSt == 0x14 || uSt == 0x2B);
    int combat    = aimState || st == 0x07 || st == 0x0A || st == 0x0D || st == 0x0E
                 || st == 0x26 || st == 0x27 || st == 0x2C || st == 0x2D;   /* weapon out or being drawn */
    int kicking   = (st == 0x25 || st == 0x26 || st == 0x27 || st == 0x2C || st == 0x2D);

    /* Only allow Modern Movement in genuine idle/walk/run/turn states ([char + 0x5A],
     * verified via state dispatcher at 0x44B1ED). Excludes zombie bites, knockdowns,
     * prone/get-up, pickups, doors, and scripted animations. */
    int canMove = (charIdx < 3)
               && (st == 0x00 || st == 0x05 || st == 0x06 || st == 0x0D || st == 0x0E ||
                   st == 0x17 || st == 0x18 || st == 0x19 || st == 0x33 || st == 0x34 ||
                   st == 0x36 || st == 0x40);

    int ltDown = any && lt > 80;
    int bDown  = any && (btns & 0x2000);
    int blockMove = 0;   /* hold the pad's movement back, so the game reaches idle and takes Space */

    if (any) {
        if (btns & 0x1000) { SetKey(keys, km[5]); SetKey(keys, 0x1C); }
        if (g_char_swap_select) {
            if (btns & 0x0020) SetKey(keys, km[8]);           /* View / Share -> switch character */
            if (btns & 0x8000) SetKey(keys, km[9]);           /* Y / Triangle -> inventory */
        } else {
            if (btns & (0x0100 | 0x0200)) SetKey(keys, km[8]); /* LB / RB -> switch character */
            if (btns & 0x0020) SetKey(keys, km[9]);           /* View / Share -> inventory */
        }
        if (btns & 0x0010) SetKey(keys, 0x01);

        if (!inGameplay) {
            if (rt > 80 || (btns & 0x4000)) SetKey(keys, km[7]);
        } else {
            /* RT / X: run without the weapon out (both fire in the stance, see below).
             * Never LCtrl in the stance: there it would kick. */
            if ((rt > 80 || (btns & 0x4000)) && !combat) SetKey(keys, km[7]);

            /* Stance: right stick down = aim down, released/up = aim level (the game has no aiming up);
             * RT / X fire in whichever pose; right stick left/right turns (the game turns the body past its limit). */
            if (aimState) {
                /* Axes kept apart: aiming down needs a mostly downward stick, turning a clearly sideways one
                 * (x at least 0.7 * y), so a slightly sideways stick while aiming down does not turn. */
                int ax = rsx < 0 ? -rsx : rsx, ay = rsy < 0 ? -rsy : rsy;
                if (rsy < -16000 && ay * 10 > ax * 7) g_aim_down = 1;
                else if (rsy > -9000) g_aim_down = 0;
                if (g_aim_down && poseLevel) SetKey(keys, km[6]);        /* lower */
                else if (!g_aim_down && poseDown) SetKey(keys, km[5]);   /* raise */
                else if (rt > 80 || (btns & 0x4000)) {
                    if (poseLevel) SetKey(keys, km[5]);                  /* fire */
                    else if (poseDown) SetKey(keys, km[6]);              /* fire downwards */
                }
                /* The game turns slowly (0.01375 rad) for the first 2 frames a key is held, then fast
                 * (0.11 rad, 0x44DAB3). Partly tilted: press 2 of 3 frames -> always the slow step.
                 * Fully tilted: hold -> fast. */
                int turnDir = 0;
                if (ax > 12000 && ax * 10 > ay * 7) turnDir = rsx < 0 ? -1 : 1;
                int turnNow = 0;
                if (turnDir && walkArmed) {
                    /* Walking with the weapon the game always turns 0.11 rad per pressed frame (0x419DD1 /
                     * 0x419F81): press only on a share of frames that grows with the tilt (12 % .. 100 %). */
                    int a = ax > 32767 ? 32767 : ax;
                    g_turn_acc += 120 + (880 * (a - 12000)) / 20767;
                    if (g_turn_acc >= 1000) { g_turn_acc -= 1000; turnNow = 1; }
                } else if (turnDir) {
                    turnNow = (ax >= 28000 || (++g_turn_tick % 3) != 0);
                    g_turn_acc = 0;
                } else {
                    g_turn_acc = 0;
                }
                if (turnNow) {
                    if (turnDir < 0) { SetKey(keys, km[0]); SetKey(keys, 0xCB); }
                    else             { SetKey(keys, km[1]); SetKey(keys, 0xCD); }
                }
            } else {
                g_aim_down = 0;
            }
        }

        if (bDown && !inGameplay) {
            g_b_was_menu_back = 1;                            /* B in menus = back, until released */
            SetKey(keys, 0x01);
        }
    }
    if (!bDown) g_b_was_menu_back = 0;

    if (!inGameplay || charIdx >= 3) {
        g_kick_frames = 0;          /* menus, inventory, scenes: keep combat mode as it is */
    } else {
        /* LT: combat mode (weapon out). Hold mode: while LT is held. Toggle mode: each LT press switches. */
        if (g_hold_to_aim) g_want_ready = ltDown;
        else if (ltDown && !g_lt_prev) g_want_ready = !g_want_ready;
        if (wpn == 0) g_want_ready = 0;                       /* unarmed: Space would kick, not draw */

        if (g_want_ready) {
            if (combat) g_ready_by_pad = 1;                   /* weapon is out while the pad wants it */
            else {
                if (idleLike) { SetKey(keys, km[4]); g_ready_by_pad = 1; }   /* draw */
                else if (canMove) blockMove = 1;                             /* walking: stop first */
            }
        } else if (g_ready_by_pad) {
            if (poseReady) SetKey(keys, km[4]);               /* put the weapon away */
            else if (!combat) g_ready_by_pad = 0;             /* weapon is away */
        }
        /* Toggle mode: combat mode lost otherwise (hit, scene, weapon change) -> do not draw again by itself */
        if (!g_hold_to_aim && g_ready_by_pad && !combat && !idleLike && !canMove) {
            g_want_ready = 0;
            g_ready_by_pad = 0;
        }

        /* B: one kick per press, also while walking (the game only kicks from idle or from the stance) */
        if (bDown && !g_b_prev && !g_b_was_menu_back) g_kick_frames = 30;
        if (g_kick_frames > 0) {
            g_kick_frames--;
            if (kicking) g_kick_frames = 0;                   /* started */
            else if (poseReady) SetKey(keys, km[7]);          /* armed kick from the stance */
            else if (combat) { if (st == 0x0D || st == 0x0E) blockMove = 1; }
            else if (wpn != 0) g_kick_frames = 0;             /* armed without stance: the game has no kick */
            else if (idleLike) SetKey(keys, km[4]);           /* unarmed kick */
            else if (canMove) blockMove = 1;
        }
    }
    g_lt_prev = ltDown;
    g_b_prev = bDown;

    int isAiming = combat || g_want_ready;

    /* Modern (camera-relative) movement, separately for gamepad and keyboard. An input device whose
     * switch is off keeps the original tank controls (the game's own handling of the keys). */
    int modernActive = (g_modern_pad || g_modern_kb) && inGameplay && !isAiming && canMove && !blockMove;
    float sx = 0.0f, sy = 0.0f;
    if (modernActive) {
        if (g_modern_pad && any) {
            int alx = lx < 0 ? -lx : lx;
            int aly = ly < 0 ? -ly : ly;
            if (alx > dz || aly > dz) {
                sx = (float)lx / 32767.0f;
                sy = (float)ly / 32767.0f;
            }
            if (btns & 0x0004) sx -= 1.0f;
            if (btns & 0x0008) sx += 1.0f;
            if (btns & 0x0001) sy += 1.0f;
            if (btns & 0x0002) sy -= 1.0f;
        }
        if (g_modern_kb) {
            int kbL = (keys[0xCB] & 0x80) || (km[0] < 256 && (keys[km[0]] & 0x80));
            int kbR = (keys[0xCD] & 0x80) || (km[1] < 256 && (keys[km[1]] & 0x80));
            int kbU = (keys[0xC8] & 0x80) || (km[2] < 256 && (keys[km[2]] & 0x80));
            int kbD = (keys[0xD0] & 0x80) || (km[3] < 256 && (keys[km[3]] & 0x80));
            if (kbL) sx -= 1.0f;
            if (kbR) sx += 1.0f;
            if (kbU) sy += 1.0f;
            if (kbD) sy -= 1.0f;
        }
    }

    float mag = my_sqrtf(sx * sx + sy * sy);
    if (modernActive && mag > 0.15f) {
        {
            sx /= mag;
            sy /= mag;

            /* Character pos (x,y,z) is added directly to D3D world matrix (0x42C42B,
             * no X-flip), so screen right/up in character coordinates are simply
             * columns 0 and 2 (or column 1 when top-down) of gViewMatrix. */
            const float *V = (const float *)(UINT_PTR)g_a->gViewMatrix;
            float rx = V[0];
            float rz = V[8];
            float rlen = my_sqrtf(rx * rx + rz * rz);
            if (rlen > 0.001f) { rx /= rlen; rz /= rlen; } else { rx = 1.0f; rz = 0.0f; }

            float fx = V[2];
            float fz = V[10];
            float flen = my_sqrtf(fx * fx + fz * fz);
            if (flen < 0.25f) {
                fx = V[1];
                fz = V[9];
                flen = my_sqrtf(fx * fx + fz * fz);
            }
            if (flen > 0.001f) { fx /= flen; fz /= flen; } else { fx = 0.0f; fz = 1.0f; }

            void *camPtr = *(void **)(UINT_PTR)g_a->gCamPtr;
            float stickAng = my_atan2f(sx, sy);
            if (camPtr != g_last_cam_ptr) {
                if (!(g_last_cam_ptr != NULL && g_cam_locked)) {
                    g_lock_fwd_x = fx; g_lock_fwd_z = fz;
                    g_lock_rgt_x = rx; g_lock_rgt_z = rz;
                }
                g_last_cam_ptr = camPtr;
            } else if (!g_cam_locked) {
                g_lock_fwd_x = fx; g_lock_fwd_z = fz;
                g_lock_rgt_x = rx; g_lock_rgt_z = rz;
                g_lock_stick_angle = stickAng;
                g_cam_locked = 1;
            } else {
                float da = wrap_angle(stickAng - g_lock_stick_angle);
                if (da > 0.62f || da < -0.62f) {
                    g_lock_fwd_x = fx; g_lock_fwd_z = fz;
                    g_lock_rgt_x = rx; g_lock_rgt_z = rz;
                    g_lock_stick_angle = stickAng;
                }
            }

            /* Engine forward step for angle yaw is (-sin(yaw), -cos(yaw))
             * (verified at 0x434B09 / 0x41DF02 in Patch 2.0), so world
             * direction (wx, wz) requires targetYaw = atan2(-wx, -wz). */
            float wx = sy * g_lock_fwd_x + sx * g_lock_rgt_x;
            float wz = sy * g_lock_fwd_z + sx * g_lock_rgt_z;
            float targetYaw = my_atan2f(-wx, -wz);

            if (charIdx < 3) {
                float *yawPtr = (float *)(UINT_PTR)(g_a->gCharBase + (unsigned int)charIdx * 0xAC4 + 0x1C);
                float curYaw = *yawPtr;
                float diff = wrap_angle(targetYaw - curYaw);
                const float maxTurn = 0.28f;
                if (diff >  maxTurn) diff =  maxTurn;
                if (diff < -maxTurn) diff = -maxTurn;
                *yawPtr = wrap_angle(curYaw + diff);
            }

            if (km[0] < 256) keys[km[0]] &= ~0x80;
            if (km[1] < 256) keys[km[1]] &= ~0x80;
            if (km[3] < 256) keys[km[3]] &= ~0x80;
            keys[0xCB] &= ~0x80;
            keys[0xCD] &= ~0x80;
            keys[0xD0] &= ~0x80;
            SetKey(keys, km[2]);
            SetKey(keys, 0xC8);
        }
    } else {
        g_cam_locked = 0;
        g_last_cam_ptr = *(void **)(UINT_PTR)g_a->gCamPtr;

        /* Pressing Esc or B while inside our Save/Load slot page returns to the parent menu */
        if (g_submenu_mode != 0 && !inGameplay) {
            int escNow = ((keys[0x01] & 0x80) != 0);
            if (escNow && !g_submenu_esc_held) {
                g_submenu_esc_held = 1;
                ExitSlotSubmenu();
            } else if (!escNow) {
                g_submenu_esc_held = 0;
            }
            keys[0x01] &= ~0x80;
        } else {
            g_submenu_esc_held = 0;
        }

        /* Gamepad -> original tank controls (menus, aiming, or modern movement off for the pad) */
        if (any && !blockMove) {
            /* Combat mode: the left stick only walks forward/back, turning is on the right stick (D-pad still turns) */
            int stickTurn = !(inGameplay && isAiming);
            if ((btns & 0x0004) || (stickTurn && lx < -dz)) { SetKey(keys, km[0]); SetKey(keys, 0xCB); }
            if ((btns & 0x0008) || (stickTurn && lx >  dz)) { SetKey(keys, km[1]); SetKey(keys, 0xCD); }
            if ((btns & 0x0001) || ly >  dz) { SetKey(keys, km[2]); SetKey(keys, 0xC8); }
            if ((btns & 0x0002) || ly < -dz) { SetKey(keys, km[3]); SetKey(keys, 0xD0); }
        }
    }
}

__attribute__((naked)) static void HookKeyboardPoll(void)
{
    __asm__ __volatile__(
        "pushal\n\t"
        "call _InjectGamepadKeys@0\n\t"
        "popal\n\t"
        "movl _g_kb_poll_byte_addr, %eax\n\t"
        "movb (%eax), %al\n\t"
        "ret\n\t"
    );
}

/* ---------------- Free Save & Load 3-Slot Submenu ---------------- */
typedef void (__cdecl *PFN_AddMenuItem)(int x, int y, int actionId, int strId);
typedef const char *(__cdecl *PFN_GetString)(void *table, int strId);
typedef void (__cdecl *PFN_SaveGame)(const char *name);
typedef unsigned short (__cdecl *PFN_ScanSaves)(const char *pattern);
typedef const char *(__cdecl *PFN_GetSaveName)(int idx);
typedef void (__cdecl *PFN_ResumeAudio)(int arg);

static int StrEqI(const char *a, const char *b)
{
    while (*a && *b) {
        char ca = *a++, cb = *b++;
        if (ca >= 'a' && ca <= 'z') ca -= 32;
        if (cb >= 'a' && cb <= 'z') cb -= 32;
        if (ca != cb) return 0;
    }
    return *a == *b;
}

static void HideUnusedMenuSprites(int visibleCount)
{
    const unsigned char *sprites = (const unsigned char *)(UINT_PTR)(g_a->gMenuState - 0x10);
    unsigned char *sprTab = (unsigned char *)(UINT_PTR)g_a->gSpriteTable;
    for (int i = visibleCount; i < 6; i++) {
        unsigned char sprId = sprites[i];
        if (sprId != 0xFF) {
            unsigned int off = (unsigned int)sprId * 0x44;
            sprTab[off + 5] = 0; /* highlight off */
            sprTab[off + 8] = 0; /* visible off */
        }
    }
}

static void HookAfterAddQuit(int x, int y, int actionId, int strId)
{
    g_submenu_mode = 0;
    PFN_AddMenuItem origAdd = (PFN_AddMenuItem)(UINT_PTR)g_a->fnAddMenuItem;
    origAdd(x, y, actionId, strId);
    g_menu_built = 1;                   /* lets a pending quicksave / quickload proceed */

    if (!g_free_save) return;
    if (*(unsigned char *)(UINT_PTR)g_a->gMenuInGame == 0) return;

    unsigned char *countPtr = (unsigned char *)(UINT_PTR)g_a->gMenuCount;
    if (*countPtr >= 6) return;

    origAdd(0x140, y + 0x13, FREE_SAVE_ACTION, FREE_SAVE_STRID);

    int n = *countPtr;
    if (n >= 3) {
        MenuItem24 *items = (MenuItem24 *)(UINT_PTR)g_a->gMenuItems;
        MenuItem24 saveItem = items[n - 1];
        for (int i = n - 1; i > 1; i--) {
            items[i] = items[i - 1];
            items[i].y = (unsigned short)(items[i].y + 0x13);
        }
        saveItem.y = (unsigned short)(items[0].y + 0x13);
        items[1] = saveItem;
    }
}

/* slot 1..3 = saves\MGSAVESLOT n, slot 0 = quicksave saves\MGSAVEQUICK */
static void BuildSlotPath(int slot, char *out)
{
    const char *pfx = slot ? "saves\\MGSAVESLOT " : "saves\\" QUICK_SAVE_FILE;
    DWORD k = 0;
    while (g_game_dir[k] && k + 32 < MAX_PATH) { out[k] = g_game_dir[k]; k++; }
    DWORD p = 0;
    while (pfx[p] && k + 2 < MAX_PATH) { out[k++] = pfx[p++]; }
    if (slot) out[k++] = (char)('0' + slot);
    out[k] = '\0';
}

static int HasNonSlotSaves(void)
{
    unsigned short cnt = ((PFN_ScanSaves)(UINT_PTR)g_a->fnScanSaves)("saves\\MGSAVE*.*");
    PFN_GetSaveName getName = (PFN_GetSaveName)(UINT_PTR)g_a->fnGetSaveName;
    for (int i = 0; i < (int)cnt; i++) {
        const char *nm = getName(i);
        if (!nm) continue;
        if (!StrEqI(nm, "MGSAVESLOT 1") && !StrEqI(nm, "MGSAVESLOT 2") && !StrEqI(nm, "MGSAVESLOT 3")
            && !StrEqI(nm, QUICK_SAVE_FILE))
            return 1;
    }
    return 0;
}

static void AppendStr(char *dst, int *k, int maxLen, const char *s)
{
    while (*s && *k + 1 < maxLen) dst[(*k)++] = *s++;
}

static void Append2Dig(char *dst, int *k, int maxLen, WORD v)
{
    if (*k + 2 < maxLen) {
        dst[(*k)++] = (char)('0' + (v / 10) % 10);
        dst[(*k)++] = (char)('0' + (v % 10));
    }
}

static const char *FormatSlotLabel(int slot, int allCaps)
{
    static char bufs[4][64];
    char *label = bufs[slot];
    int k = 0;
    if (slot == 0) {
        if (g_is_german) AppendStr(label, &k, 64, allCaps ? "SCHNELLSPEICHER" : "Schnellspeicher");
        else             AppendStr(label, &k, 64, allCaps ? "QUICKSAVE" : "Quicksave");
    } else {
        AppendStr(label, &k, 64, allCaps ? "SLOT " : "Slot ");
        label[k++] = (char)('0' + slot);
    }
    AppendStr(label, &k, 64, " - ");

    char path[MAX_PATH];
    BuildSlotPath(slot, path);
    WIN32_FILE_ATTRIBUTE_DATA fad;
    if (GetFileAttributesExA(path, GetFileExInfoStandard, &fad)) {
        FILETIME lft;
        SYSTEMTIME st;
        FileTimeToLocalFileTime(&fad.ftLastWriteTime, &lft);
        FileTimeToSystemTime(&lft, &st);
        if (g_is_german) {
            Append2Dig(label, &k, 64, st.wDay);
            AppendStr(label, &k, 64, ".");
            Append2Dig(label, &k, 64, st.wMonth);
            AppendStr(label, &k, 64, ". ");
        } else {
            Append2Dig(label, &k, 64, st.wMonth);
            AppendStr(label, &k, 64, "/");
            Append2Dig(label, &k, 64, st.wDay);
            AppendStr(label, &k, 64, " ");
        }
        Append2Dig(label, &k, 64, st.wHour);
        AppendStr(label, &k, 64, ":");
        Append2Dig(label, &k, 64, st.wMinute);
    } else {
        if (g_is_german) AppendStr(label, &k, 64, allCaps ? "LEER" : "Leer");
        else             AppendStr(label, &k, 64, allCaps ? "EMPTY" : "Empty");
    }
    label[k] = '\0';
    return label;
}

static const char *__cdecl HookGetMenuString(void *table, int strId)
{
    PFN_GetString origGet = (PFN_GetString)(UINT_PTR)g_a->fnGetString;
    if (strId == FREE_SAVE_STRID || (strId >= STRID_SLOT1 && strId <= STRID_QUICK)) {
        const char *ref = origGet(table, 0x17D);
        int allCaps = (ref && ref[0] && ref[1] >= 'A' && ref[1] <= 'Z');
        if (strId == FREE_SAVE_STRID) {
            if (g_is_german) return allCaps ? "SPIELSTAND SPEICHERN" : "Spielstand speichern";
            return allCaps ? "SAVE GAME" : "Save Game";
        }
        if (strId >= STRID_SLOT1 && strId <= STRID_SLOT3) {
            return FormatSlotLabel((strId - STRID_SLOT1) + 1, allCaps);
        }
        if (strId == STRID_QUICK) {
            return FormatSlotLabel(0, allCaps);
        }
        if (strId == STRID_MORE) {
            if (g_is_german) return allCaps ? "WEITERE SPIELSTAENDE" : "Weitere Spielstaende";
            return allCaps ? "OTHER SAVES" : "Other Saves";
        }
        if (strId == STRID_BACK) {
            if (g_is_german) return allCaps ? "ABBRECHEN" : "Abbrechen";
            return allCaps ? "BACK" : "Back";
        }
    }
    return origGet(table, strId);
}

static void EnterSlotSubmenu(int mode)
{
    unsigned char *countPtr = (unsigned char *)(UINT_PTR)g_a->gMenuCount;
    unsigned int  *selPtr   = (unsigned int  *)(UINT_PTR)(g_a->gMenuState - 4);
    MenuItem24    *items    = (MenuItem24    *)(UINT_PTR)g_a->gMenuItems;

    if (g_submenu_mode == 0) {
        g_saved_menu_count = *countPtr;
        if (g_saved_menu_count > 6) g_saved_menu_count = 6;
        g_saved_menu_sel = *selPtr;
        memcpy(g_saved_menu_items, items, (unsigned int)g_saved_menu_count * sizeof(MenuItem24));
    }

    g_submenu_mode = mode;
    unsigned short y0 = (g_saved_menu_count > 0) ? g_saved_menu_items[0].y : 0x140;
    unsigned char baseAct = (mode == 1) ? ACT_SAVE_SLOT1 : ACT_LOAD_SLOT1;
    int idx = 0;

    for (int s = 0; s < 3; s++) {
        memcpy(&items[idx], &g_saved_menu_items[0], sizeof(MenuItem24));
        items[idx].x      = 0x140;
        items[idx].y      = (unsigned short)(y0 + idx * 0x13);
        items[idx].action = (unsigned char)(baseAct + s);
        items[idx].strId  = (unsigned short)(STRID_SLOT1 + s);
        idx++;
    }

    if (mode == 2 && g_quicksave && QuickFileExists()) {
        memcpy(&items[idx], &g_saved_menu_items[0], sizeof(MenuItem24));
        items[idx].x      = 0x140;
        items[idx].y      = (unsigned short)(y0 + idx * 0x13);
        items[idx].action = ACT_LOAD_QUICK;
        items[idx].strId  = STRID_QUICK;
        idx++;
    }

    if (mode == 2 && HasNonSlotSaves()) {
        memcpy(&items[idx], &g_saved_menu_items[0], sizeof(MenuItem24));
        items[idx].x      = 0x140;
        items[idx].y      = (unsigned short)(y0 + idx * 0x13);
        items[idx].action = ACT_LOAD_MORE;
        items[idx].strId  = STRID_MORE;
        idx++;
    }

    memcpy(&items[idx], &g_saved_menu_items[0], sizeof(MenuItem24));
    items[idx].x      = 0x140;
    items[idx].y      = (unsigned short)(y0 + idx * 0x13);
    items[idx].action = ACT_SLOT_BACK;
    items[idx].strId  = STRID_BACK;
    idx++;

    *countPtr = (unsigned char)idx;
    *selPtr   = 0;
    HideUnusedMenuSprites(idx);
}

static void ExitSlotSubmenu(void)
{
    if (g_submenu_mode == 0) return;
    unsigned char *countPtr = (unsigned char *)(UINT_PTR)g_a->gMenuCount;
    unsigned int  *selPtr   = (unsigned int  *)(UINT_PTR)(g_a->gMenuState - 4);
    MenuItem24    *items    = (MenuItem24    *)(UINT_PTR)g_a->gMenuItems;

    memcpy(items, g_saved_menu_items, (unsigned int)g_saved_menu_count * sizeof(MenuItem24));
    *countPtr = g_saved_menu_count;
    *selPtr   = (g_saved_menu_sel < g_saved_menu_count) ? g_saved_menu_sel : 0;
    g_submenu_mode = 0;
    HideUnusedMenuSprites(g_saved_menu_count);
}

/* Saves under the given name (file saves\MGSAVE<name>) and closes the pause menu, like the
 * game's own save path. Must be called while the in-game pause menu is open. */
static void DoSaveNamed(const char *name)
{
    ((PFN_SaveGame)(UINT_PTR)g_a->fnSaveGame)(name);
    *(unsigned short *)(UINT_PTR)g_a->gSaveCount = ((PFN_ScanSaves)(UINT_PTR)g_a->fnScanSaves)("saves\\MGSAVE*.*");
    g_submenu_mode = 0;
    *(unsigned short *)(UINT_PTR)(g_a->gMenuState - 8) = 1;
    *(unsigned char  *)(UINT_PTR)g_a->gMenuState       = 5;
    ((PFN_ResumeAudio)(UINT_PTR)g_a->fnResumeAudio)(0);
}

/* Starts loading the save whose file name is <target> (e.g. "MGSAVESLOT 1"). Returns 0 if it does not exist. */
static int DoLoadNamed(const char *target)
{
    unsigned short cnt = ((PFN_ScanSaves)(UINT_PTR)g_a->fnScanSaves)("saves\\MGSAVE*.*");
    *(unsigned short *)(UINT_PTR)g_a->gSaveCount = cnt;
    PFN_GetSaveName getName = (PFN_GetSaveName)(UINT_PTR)g_a->fnGetSaveName;

    for (int i = 0; i < (int)cnt; i++) {
        const char *nm = getName(i);
        if (nm && StrEqI(nm, target)) {
            g_submenu_mode = 0;
            *(unsigned short *)(UINT_PTR)(g_a->gMenuState + 4) = (unsigned short)i;
            *(unsigned short *)(UINT_PTR)(g_a->gMenuState - 8) = 1;
            *(unsigned char  *)(UINT_PTR)g_a->gMenuState       = 4;
            return 1;
        }
    }
    return 0;
}

static void DoSaveSlot(int slot)
{
    char name[8] = { 'S', 'L', 'O', 'T', ' ', (char)('0' + slot), 0, 0 };
    DoSaveNamed(name);
}

static void DoLoadSlot(int slot)
{
    char target[16] = { 'M', 'G', 'S', 'A', 'V', 'E', 'S', 'L', 'O', 'T', ' ', (char)('0' + slot), 0, 0, 0, 0 };
    DoLoadNamed(target);   /* slot empty: stay on the load page */
}

/* ---------------- Quicksave / Quickload (F5 / F9) ----------------
 * Uses the same proven path as the pause-menu save: F5/F9 open the pause menu (Esc pulse),
 * and as soon as the game has built it (HookAfterAddQuit), the quick save is written / loaded
 * and the menu closes again. The quicksave has its own file (saves\MGSAVEQUICK) and never
 * touches slots 1-3 or terminal saves. */
static int QuickFileExists(void)
{
    char path[MAX_PATH];
    DWORD k = 0;
    const char *rel = "saves\\" QUICK_SAVE_FILE;
    while (g_game_dir[k] && k + 32 < MAX_PATH) { path[k] = g_game_dir[k]; k++; }
    for (DWORD p = 0; rel[p] && k + 1 < MAX_PATH; p++) path[k++] = rel[p];
    path[k] = '\0';
    return GetFileAttributesA(path) != INVALID_FILE_ATTRIBUTES;
}

static void QuickTick(unsigned char *keys, int inGameplay)
{
    if (!g_quicksave || !g_menu_hooks) return;

    int f5 = (keys[DIK_F5_KEY] & 0x80) != 0;
    int f9 = (keys[DIK_F9_KEY] & 0x80) != 0;
    keys[DIK_F5_KEY] &= ~0x80;          /* the game never sees F5 / F9 */
    keys[DIK_F9_KEY] &= ~0x80;
    int f5Down = f5 && !g_f5_held, f9Down = f9 && !g_f9_held;
    g_f5_held = f5;
    g_f9_held = f9;

    if (g_quick_pending == 0) {
        if (!inGameplay || g_submenu_mode != 0) return;
        if (f5Down || (f9Down && QuickFileExists())) {
            g_quick_pending = f5Down ? 1 : 2;
            g_quick_wait = 0;
            g_menu_built = 0;
            SetKey(keys, 0x01);         /* open the pause menu */
        }
        return;
    }

    if (++g_quick_wait > 120) {         /* menu did not open (e.g. cut scene): give up */
        g_quick_pending = 0;
        return;
    }
    if (inGameplay || !g_menu_built || *(unsigned char *)(UINT_PTR)g_a->gMenuInGame == 0) return;

    if (g_quick_pending == 1) DoSaveNamed(QUICK_SAVE_NAME);
    else DoLoadNamed(QUICK_SAVE_FILE);
    g_quick_pending = 0;
}

/* ---------------- Cheats (official Patch 2.0 cheat flags, set from the launcher) ---------------- */
static void CheatTick(int inGameplay)
{
    if (!inGameplay) return;
    if (g_cheat_items  && g_a->gCheatInfItems) *(unsigned char *)(UINT_PTR)g_a->gCheatInfItems = 1;
    if (g_cheat_god    && g_a->gCheatGodMode)  *(unsigned char *)(UINT_PTR)g_a->gCheatGodMode  = 1;
    if (g_cheat_poison && g_a->gCheatNoPoison) *(unsigned char *)(UINT_PTR)g_a->gCheatNoPoison = 1;
}

/* Return codes for HookMenuLoadDispatch:
 *   0 = handled cleanly (return from menu handler)
 *   1 = fall through to original Load Game menu (menuLoadOrig)
 *   2 = fall through to normal non-Load dispatch (menuNotLoad) */
__attribute__((used)) int __stdcall HandleMenuAction(unsigned int action)
{
    if (action == FREE_SAVE_ACTION) {
        EnterSlotSubmenu(1);
        return 0;
    }
    if (action == 0x27) {
        if (!g_free_save) return 1;    /* hooks only present for quicksave: keep the original load menu */
        EnterSlotSubmenu(2);
        return 0;
    }
    if (action >= ACT_SAVE_SLOT1 && action <= ACT_SAVE_SLOT3) {
        DoSaveSlot((int)(action - ACT_SAVE_SLOT1) + 1);
        return 0;
    }
    if (action >= ACT_LOAD_SLOT1 && action <= ACT_LOAD_SLOT3) {
        DoLoadSlot((int)(action - ACT_LOAD_SLOT1) + 1);
        return 0;
    }
    if (action == ACT_LOAD_QUICK) {
        DoLoadNamed(QUICK_SAVE_FILE);
        return 0;
    }
    if (action == ACT_SLOT_BACK) {
        ExitSlotSubmenu();
        return 0;
    }
    if (action == ACT_LOAD_MORE) {
        ExitSlotSubmenu();
        return 1;
    }
    return 2;
}

__attribute__((naked)) static void HookMenuLoadDispatch(void)
{
    __asm__ __volatile__(
        "pushal\n\t"
        "movzbl %al, %eax\n\t"
        "pushl %eax\n\t"
        "call _HandleMenuAction@4\n\t"
        "cmpl $0, %eax\n\t"
        "je 1f\n\t"
        "cmpl $1, %eax\n\t"
        "je 2f\n\t"
        "popal\n\t"
        "jmp *_g_menu_not_load_addr\n\t"
        "1:\n\t"
        "popal\n\t"
        "jmp *_g_menu_ret_addr\n\t"
        "2:\n\t"
        "popal\n\t"
        "jmp *_g_menu_load_orig_addr\n\t"
    );
}

static void __cdecl HookCleanupComplete(const char *msg)
{
    typedef void (__cdecl *PFN_Log)(const char *);
    ((PFN_Log)(UINT_PTR)g_a->fnLog)(msg);
    ShowCursor(TRUE);
    TerminateProcess(GetCurrentProcess(), 0);
}

static void ApplyPatches(HMODULE self)
{
    /* Detect executable build (Retail 1.0 vs Official Patch 2.0/3.0) */
    static const unsigned char sig_di[4] = { 0x6A, 0x06, 0x51, 0x8B };
    if (MatchBytes(g_v10.diJoyCoop, sig_di, 4) && MatchBytes(g_v10.diKbCoop, sig_di, 4)) {
        g_a = &g_v10;
    } else if (MatchBytes(g_v30.diJoyCoop, sig_di, 4) && MatchBytes(g_v30.diKbCoop, sig_di, 4)) {
        g_a = &g_v30;
    } else {
        return; /* Unknown build: still provide D3DRMMatrixFromQuaternion safely */
    }
    g_kb_poll_byte_addr   = g_a->gKbPollByte;
    g_menu_load_orig_addr = g_a->menuLoadOrig;
    g_menu_not_load_addr  = g_a->menuNotLoad;
    g_menu_ret_addr       = g_a->menuActionRet;

    char iniPath[MAX_PATH];
    DWORD n = GetModuleFileNameA(self, iniPath, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return;
    while (n > 0 && iniPath[n - 1] != '\\' && iniPath[n - 1] != '/') n--;
    DWORD dirLen = n;
    memcpy(g_game_dir, iniPath, dirLen < MAX_PATH ? dirLen : MAX_PATH - 1);
    g_game_dir[dirLen < MAX_PATH ? dirLen : MAX_PATH - 1] = '\0';

    const char *gerProbe = "speech\\ger_inc.ath";
    DWORD p = 0;
    while (gerProbe[p] && dirLen + p + 1 < MAX_PATH) { iniPath[dirLen + p] = gerProbe[p]; p++; }
    iniPath[dirLen + p] = '\0';
    g_is_german = (GetFileAttributesA(iniPath) != INVALID_FILE_ATTRIBUTES) ? 1 : 0;

    const char *name = "MartianGothicHD.ini";
    DWORD i = 0;
    while (name[i] && dirLen + i + 1 < MAX_PATH) { iniPath[dirLen + i] = name[i]; i++; }
    iniPath[dirLen + i] = '\0';

    g_controller_enabled = GetPrivateProfileIntA("controller", "enabled", 1, iniPath) != 0;
    g_deadzone_pct       = GetPrivateProfileIntA("controller", "deadzone", 20, iniPath);
    if (g_deadzone_pct < 5)  g_deadzone_pct = 5;   /* same range as the launcher slider */
    if (g_deadzone_pct > 50) g_deadzone_pct = 50;
    {
        char swap[16];
        GetPrivateProfileStringA("controller", "char_swap", "lbrb", swap, sizeof(swap), iniPath);
        g_char_swap_select = StrEqI(swap, "select");
    }
    /* 1.0.x had one switch (modern_movement) for gamepad AND keyboard; it now only seeds the gamepad switch */
    g_modern_pad         = GetPrivateProfileIntA("controller", "modern_pad",
                               GetPrivateProfileIntA("controller", "modern_movement", 1, iniPath), iniPath) != 0;
    g_modern_kb          = GetPrivateProfileIntA("controller", "modern_keyboard", 0, iniPath) != 0;
    g_hold_to_aim        = GetPrivateProfileIntA("controller", "hold_to_aim", 1, iniPath) != 0;
    g_free_save          = GetPrivateProfileIntA("game", "free_save_menu", 1, iniPath) != 0;
    g_skip_intro         = GetPrivateProfileIntA("game", "skip_intro", 0, iniPath) != 0;
    g_quicksave          = GetPrivateProfileIntA("game", "quicksave", 1, iniPath) != 0;
    /* Cheats exist only in builds with the Patch 2.0 cheat code (flag address != 0) */
    g_cheat_god          = g_a->gCheatGodMode  && GetPrivateProfileIntA("cheats", "god_mode", 0, iniPath) != 0;
    g_cheat_poison       = g_a->gCheatNoPoison && GetPrivateProfileIntA("cheats", "no_poison", 0, iniPath) != 0;
    g_cheat_items        = g_a->gCheatInfItems && GetPrivateProfileIntA("cheats", "infinite_items", 0, iniPath) != 0;

    /* 1. ADPCM Win9x registry check bypass */
    if (GetPrivateProfileIntA("game", "adpcm_fix", 1, iniPath) != 0) {
        static const unsigned char exp_adpcm[3] = { 0x51, 0x56, 0x68 };
        static const unsigned char pat_adpcm[3] = { 0xB0, 0x01, 0xC3 };
        PatchBytes(g_a->adpcmCheck, exp_adpcm, pat_adpcm, 3);
    }

    /* 2. Unlimited saves per terminal */
    if (GetPrivateProfileIntA("game", "unlimited_saves", 1, iniPath) != 0) {
        static const unsigned char exp_save[2] = { 0xFE, 0xC9 };
        static const unsigned char pat_save[2] = { 0x90, 0x90 };
        PatchBytes(g_a->saveDec, exp_save, pat_save, 2);
    }

    /* 3. DirectInput 7 background cooperative level & non-fatal joystick Acquire */
    {
        static const unsigned char exp_coop[2] = { 0x6A, 0x06 };
        static const unsigned char pat_coop[2] = { 0x6A, 0x0A };
        PatchBytes(g_a->diJoyCoop, exp_coop, pat_coop, 2);
        PatchBytes(g_a->diKbCoop,  exp_coop, pat_coop, 2);

        static const unsigned char exp_acq[2] = { 0x74, 0x0D };
        static const unsigned char pat_acq[2] = { 0xEB, 0x0D };
        PatchBytes(g_a->diJoyAcqBranch, exp_acq, pat_acq, 2);
    }

    /* 4. Original 160-line backbuffer overflow fix (lPitch * 640 -> * 480) */
    {
        static const unsigned char exp_clr[8] = { 0x8D, 0x0C, 0x80, 0x33, 0xC0, 0xC1, 0xE1, 0x07 };
        static const unsigned char pat_clr[8] = { 0x69, 0xC8, 0xE0, 0x01, 0x00, 0x00, 0x33, 0xC0 };
        PatchBytes(g_a->backbufClr1, exp_clr, pat_clr, 8);
        PatchBytes(g_a->backbufClr2, exp_clr, pat_clr, 8);
    }

    /* 4b. Uncut: always use red blood. The German language ("ger") makes the game load the green
     *     mesh\gblood instead of mesh\blood (the only cut of the German release); both ship on the CD.
     *     "cmp cl,'g'; jne +7" -> "cmp cl,'g'; jmp +7" (always takes the "blood" path). */
    {
        static const unsigned char exp_blood[5] = { 0x80, 0xF9, 0x67, 0x75, 0x07 };
        if (MatchBytes(g_a->bloodLangCmp, exp_blood, 5)) {
            static const unsigned char exp_jne[2] = { 0x75, 0x07 };
            static const unsigned char pat_jmp[2] = { 0xEB, 0x07 };
            PatchBytes(g_a->bloodLangCmp + 3, exp_jne, pat_jmp, 2);
        }
    }

    /* 5. Native OOTB Xbox & PlayStation Controller + Modern Movement / Aim / Intro-Skip */
    /* Hook site must be "mov al, [gKbPollByte]" (A0 + abs32), which HookKeyboardPoll re-executes. */
    const unsigned char *kbSite = (const unsigned char *)(UINT_PTR)g_a->kbPollHook;
    if ((g_controller_enabled || g_modern_pad || g_modern_kb || g_skip_intro
         || g_quicksave || g_cheat_god || g_cheat_poison || g_cheat_items)
        && kbSite[0] == 0xA0 && *(const unsigned int *)(kbSite + 1) == g_a->gKbPollByte) {
        WriteCallOrJmp(g_a->kbPollHook, 0xE8, (void *)HookKeyboardPoll);
    }

    /* 6. Free Save & Load 3-Slot Submenu (also needed by Quicksave/Quickload, which use the pause menu) */
    static const unsigned char exp_load_cmp[2] = { 0x3C, 0x27 }; /* cmp al, 0x27 (Load Game action) */
    if ((g_free_save || g_quicksave) && IsCallTo(g_a->menuQuitCall, g_a->fnAddMenuItem)
                    && IsCallTo(g_a->menuStrCall,  g_a->fnGetString)
                    && MatchBytes(g_a->menuLoadCmp, exp_load_cmp, 2)) {
        WriteCallOrJmp(g_a->menuQuitCall, 0xE8, (void *)HookAfterAddQuit);
        WriteCallOrJmp(g_a->menuStrCall,  0xE8, (void *)HookGetMenuString);
        WriteCallOrJmp(g_a->menuLoadCmp,  0xE9, (void *)HookMenuLoadDispatch);
        g_menu_hooks = 1;
    }

    /* 7. Clean process exit right after "Cleanup complete" */
    if (IsCallTo(g_a->cleanupLogCall, g_a->fnLog)) {
        WriteCallOrJmp(g_a->cleanupLogCall, 0xE8, (void *)HookCleanupComplete);
    }
}

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpReserved)
{
    (void)lpReserved;
    if (fdwReason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(hinstDLL);
        /* The game is not DPI aware: at 150/200 % display scaling Windows virtualises its window and the borderless
           fullscreen picture lands shifted to the bottom right. Same effect as the compatibility setting
           "Override high DPI scaling: Application" (HIGHDPIAWARE), but for every install folder. user32 is already
           loaded (the game imports it), so this only sets a process flag before the first window exists. */
        {
            HMODULE u32 = GetModuleHandleA("user32.dll");
            if (u32) {
                typedef BOOL (WINAPI *PFN_DPI)(void);
                PFN_DPI setAware = (PFN_DPI)(void *)GetProcAddress(u32, "SetProcessDPIAware");
                if (setAware) setAware();
            }
        }
        ApplyPatches(hinstDLL);
    }
    return TRUE;
}
