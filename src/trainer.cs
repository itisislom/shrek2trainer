using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;

public class TrainerForm : Form
{
    // ─── WinAPI ───────────────────────────────────────────────────────────────
    // Note: coin memory-scanning was removed entirely. UE Explorer confirmed
    // HudItemCoins.GetCount() calls GetInventoryCount('Coin') — it's computed
    // on the fly from an inventory-collection object, not a fixed raw int
    // anywhere in memory, so scanning for it can never work reliably.
    // ShrekController already exposes `exec function AddCoins(int H)` — the
    // same exec-command keybind mechanism that already drives F12=god and
    // Insert=fly|ghost is used to trigger it. No memory access needed at all.

    [DllImport("user32.dll")] static extern IntPtr FindWindow(string cn, string wn);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] p, int sz);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)]   public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT
    { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT
    { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct HARDWAREINPUT
    { public uint uMsg; public ushort wParamL, wParamH; }

    const uint INPUT_KEYBOARD  = 1;
    const uint KEYEVENTF_KEYUP = 0x0002;
    const uint WM_KEYDOWN      = 0x0100;
    const uint WM_KEYUP        = 0x0101;

    // ─── Key helpers ─────────────────────────────────────────────────────────

    static void PressKeyDown(ushort vk) { INPUT[] i = new INPUT[1]; i[0].type = INPUT_KEYBOARD; i[0].u.ki.wVk = vk; SendInput(1, i, Marshal.SizeOf(typeof(INPUT))); }
    static void PressKeyUp  (ushort vk) { INPUT[] i = new INPUT[1]; i[0].type = INPUT_KEYBOARD; i[0].u.ki.wVk = vk; i[0].u.ki.dwFlags = KEYEVENTF_KEYUP; SendInput(1, i, Marshal.SizeOf(typeof(INPUT))); }

    static void PostKeyToGame(IntPtr hwnd, ushort vk)
    {
        PostMessage(hwnd, WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
        Thread.Sleep(60);
        PostMessage(hwnd, WM_KEYUP,   (IntPtr)vk, IntPtr.Zero);
    }

    static IntPtr FindGameHwnd()
    {
        IntPtr h = FindWindow("WinDrv.WindowsClient", null);
        if (h == IntPtr.Zero) h = FindWindow("UnrealWindow", null);
        if (h == IntPtr.Zero)
        {
            var procs = Process.GetProcessesByName("game");
            if (procs.Length > 0) h = procs[0].MainWindowHandle;
        }
        return h;
    }

    // ─── Level data ───────────────────────────────────────────────────────────

    static readonly string[] LevelMaps = {
        "", "1_Shreks_Swamp", "2_Carriage_Hijack",
        "3_The_Hunt_Part1", "3_The_Hunt_Part2", "3_The_Hunt_Part3", "3_The_Hunt_Part4",
        "4_FGM_Office", "4_FGM_PIB", "5_FGM_Donkey",
        "6_Hamlet", "6_Hamlet_Mine", "6_Hamlet_End",
        "7_Prison_Donkey", "8_Prison_PIB", "9_Prison_Shrek",
        "10_Castle_Siege", "11_FGM_Battle",
        "Beanstalk_bonus", "Beanstalk_bonus_dawn", "Beanstalk_bonus_knight"
    };
    static readonly string[] LevelNamesEN = {
        "Main Menu", "Level 1 – Shrek's Swamp", "Level 2 – Carriage Hijack",
        "Level 3 – The Hunt Part 1", "Level 3 – The Hunt Part 2",
        "Level 3 – The Hunt Part 3", "Level 3 – The Hunt Part 4",
        "Level 4 – FGM Office", "Level 4 – PIB",
        "Level 5 – FGM Donkey", "Level 6 – Hamlet",
        "Level 6 – Hamlet Mine", "Level 6 – Hamlet End",
        "Level 7 – Prison Donkey", "Level 8 – Prison PIB",
        "Level 9 – Prison Shrek", "Level 10 – Castle Siege",
        "Level 11 – FGM Battle", "Bonus – Beanstalk",
        "Bonus – Beanstalk Dawn", "Bonus – Beanstalk Knight"
    };
    static readonly string[] LevelNamesRU = {
        "Главное меню", "Уровень 1 – Болото Шрека", "Уровень 2 – Захват кареты",
        "Уровень 3 – Охота Ч.1", "Уровень 3 – Охота Ч.2",
        "Уровень 3 – Охота Ч.3", "Уровень 3 – Охота Ч.4",
        "Уровень 4 – Офис ФКМ", "Уровень 4 – КвБ",
        "Уровень 5 – ФКМ и Осёл", "Уровень 6 – Гамлет",
        "Уровень 6 – Шахта Гамлет", "Уровень 6 – Конец Гамлет",
        "Уровень 7 – Тюрьма Осёл", "Уровень 8 – Тюрьма КвБ",
        "Уровень 9 – Тюрьма Шрек", "Уровень 10 – Осада замка",
        "Уровень 11 – Битва с ФКМ", "Бонус – Бобовый стебель",
        "Бонус – Бобовый стебель (рассвет)", "Бонус – Бобовый стебель (рыцарь)"
    };

    // Character keys are mapped to F13-F22 so the game never sees raw F1-F10.
    // The trainer intercepts F1-F10 and posts the corresponding F13-F22 instead.
    // F9 (BossFGM) intentionally omitted — class BossFGM extends BossPawn, not
    // KWPawn, so SwitchControlToPawn can never find it.  F10 (Mongo) is kept
    // with the correct tag from the cutscene files (PawnTag=MONGO).
    static readonly string[] Bindings = {
        "F13=SwitchControlToPawn shrek",
        "F14=SwitchControlToPawn humanshrek",
        "F15=SwitchControlToPawn donkey",
        "F16=SwitchControlToPawn donkey",
        "F17=SwitchControlToPawn pib",
        "F18=SwitchControlToPawn fiona",
        "F19=SwitchControlToPawn king",
        "F20=SwitchControlToPawn MONGO",
        "F21=SwitchControlToPawn MONGOWITHOUTSHREK",
        "F22=SwitchControlToPawn MONGO",
        "F11=ToggleConsole",
        "F12=i am the best | god",
        "Insert=fly | ghost",
        "Delete=walk",
        "Home=AddCoins 100",
        "PageUp=AddCoins 1000",
        "End=AddCoins 10000",
        "PageDown=AddCoins 50000"
    };

    // ─── State ────────────────────────────────────────────────────────────────

    bool noclipEnabled, godModeEnabled, noclipShiftDown, noclipSpaceDown;
    bool insertPrev, deletePrev, f12Prev;
    bool[] fKeyPrev = new bool[10]; // F1–F10 tracking
    bool autoSpawn = false;
    string lang = "EN";
    string gameDir, gameExe;

    // Character-level VK mapping for INI-bind approach, plus
    // Unreal class-name mapping for the auto-spawn console approach.
    static readonly string[] CharTags = { "shrek", "humanshrek", "donkey", "donkey",
                                          "pib",   "fiona",      "king",   "MONGO",
                                          "MONGOWITHOUTSHREK", "MONGO" };
    static readonly string[] CharClasses = { "SHGame.Shrek",           "SHGame.HumanShrek",
                                             "SHGame.Donkey",          "SHGame.Donkey",
                                             "SHGame.PussInBoots",     "SHGame.Fiona",
                                             "SHGame.KingHarold",      "SHGame.Mongo",
                                             "SHGame.MongoWithoutShrek","SHGame.Mongo" };

    // ─── Controls ─────────────────────────────────────────────────────────────

    Label   lblTitle, lblAuthor, lblStatus;
    Button  btnLangEN, btnLangRU;
    TabControl tabs;
    TabPage tabTrainer, tabLevels;

    Button  btnNoclip, btnGodMode;

    GroupBox grpCoins;
    Label   lblCoinsHint, lblCoinsStatus;
    Button  btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000;

    Label   lblGuide;
    ListBox lstLevels;
    Button  btnLaunchLevel, btnLaunchWithTrainer;
    Label   lblLevelHint;
    System.Windows.Forms.Timer loopTimer;

    // ── Shrek palette: swamp greens + ogre gold ────────────────────────────────
    Color cBg     = Color.FromArgb(20, 32, 18);
    Color cHeader = Color.FromArgb(13, 21, 11);
    Color cCard   = Color.FromArgb(40, 56, 32);
    Color cAccent = Color.FromArgb(107, 168, 46);
    Color cGreen  = Color.FromArgb(76, 153, 40);
    Color cRed    = Color.FromArgb(196, 74, 48);
    Color cGold   = Color.FromArgb(224, 178, 56);
    Color cText   = Color.FromArgb(236, 232, 210);
    Color cMuted  = Color.FromArgb(168, 180, 150);

    // ─── Init ────────────────────────────────────────────────────────────────

    public TrainerForm()
    {
        // Find game root: first try our own dir, then walk up one level.
        string exeDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
        gameDir = exeDir;
        string probe = Path.Combine(gameDir, "System", "game.exe");
        if (!File.Exists(probe))
        {
            gameDir = Path.GetDirectoryName(exeDir); // walk up (trainer_repo → game root)
            probe = Path.Combine(gameDir, "System", "game.exe");
        }
        if (!File.Exists(probe)) gameDir = exeDir; // fallback
        gameExe = Path.Combine(gameDir, "System", "game.exe");
        if (!File.Exists(gameExe)) gameExe = "";
        InitializeComponent();
        UpdateLanguage();
        // Write bindings so they're active the moment the game reads its ini.
        string sysDir = Path.Combine(gameDir, "System");
        if (Directory.Exists(sysDir)) ApplyIniBindings(sysDir);
    }

    void InitializeComponent()
    {
        Text = "Shrek 2 Trainer – Made by Islom Sadriddinov";
        Size = new Size(520, 580);
        MinimumSize = MaximumSize = new Size(520, 580);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = cBg;
        StartPosition = FormStartPosition.CenterScreen;

        Font fUI   = new Font("Segoe UI", 9.5f);
        Font fBold = new Font("Segoe UI Semibold", 10f);
        Font fH1   = new Font("Segoe UI", 15f, FontStyle.Bold);

        // Header
        Panel pnlHeader = new Panel { Size = new Size(520, 64), Location = Point.Empty, BackColor = cHeader };
        Controls.Add(pnlHeader);

        lblTitle  = new Label { Font = fH1, ForeColor = cAccent, Location = new Point(16, 12), AutoSize = true };
        lblAuthor = new Label { Text = "Made by Islom Sadriddinov", Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cGold, Location = new Point(18, 40), AutoSize = true };
        pnlHeader.Controls.AddRange(new Control[] { lblTitle, lblAuthor });

        btnLangEN = MakeLangBtn("EN", new Point(405, 19));
        btnLangEN.Click += (s, e) => { lang = "EN"; UpdateLanguage(); };
        btnLangRU = MakeLangBtn("RU", new Point(448, 19));
        btnLangRU.Click += (s, e) => { lang = "RU"; UpdateLanguage(); };
        pnlHeader.Controls.AddRange(new Control[] { btnLangEN, btnLangRU });

        // Swamp-gold divider under the header
        Panel pnlDivider = new Panel { Size = new Size(520, 3), Location = new Point(0, 64), BackColor = cGold };
        Controls.Add(pnlDivider);

        lblStatus = new Label { Font = fBold, ForeColor = cRed, Location = new Point(16, 74), Size = new Size(488, 24) };
        Controls.Add(lblStatus);

        // Tabs
        tabs = new TabControl { Location = new Point(12, 104), Size = new Size(490, 432), Font = fUI };
        tabTrainer = new TabPage { BackColor = cBg };
        tabLevels  = new TabPage { BackColor = cBg };
        tabs.Controls.AddRange(new Control[] { tabTrainer, tabLevels });
        Controls.Add(tabs);

        // ── Trainer tab ──────────────────────────────────────────────────────

        btnNoclip  = MakeBtn(new Point(8, 12), new Size(222, 50), fBold, cRed);
        btnNoclip.Click  += (s, e) => { if (!CheckGame()) return; new Thread(ToggleNoclip) { IsBackground = true }.Start(); };
        btnGodMode = MakeBtn(new Point(242, 12), new Size(222, 50), fBold, cRed);
        btnGodMode.Click += (s, e) => { if (!CheckGame()) return; new Thread(ToggleGodMode) { IsBackground = true }.Start(); };
        tabTrainer.Controls.AddRange(new Control[] { btnNoclip, btnGodMode });

        // ── Coins group ──────────────────────────────────────────────────────
        // Fires ShrekController.AddCoins(H) directly via a keybind — no memory
        // reading/writing, no console. Instant and 100% reliable.

        grpCoins = new GroupBox { Font = fBold, ForeColor = cGold, Size = new Size(472, 128), Location = new Point(8, 74) };
        tabTrainer.Controls.Add(grpCoins);

        lblCoinsHint = new Label { Font = fUI, ForeColor = cMuted, Location = new Point(12, 24), Size = new Size(448, 20) };
        grpCoins.Controls.Add(lblCoinsHint);

        btnCoins100   = MakeBtn(new Point(12, 50),  new Size(105, 34), fBold, cGold);
        btnCoins1000  = MakeBtn(new Point(125, 50), new Size(105, 34), fBold, cGold);
        btnCoins10000 = MakeBtn(new Point(238, 50), new Size(105, 34), fBold, cGold);
        btnCoins50000 = MakeBtn(new Point(351, 50), new Size(109, 34), fBold, cGold);
        foreach (Button b in new[] { btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000 })
            b.ForeColor = Color.FromArgb(30, 24, 8);

        btnCoins100.Click   += (s, e) => AddCoinsHotkey(0x24, "100");
        btnCoins1000.Click  += (s, e) => AddCoinsHotkey(0x21, "1,000");
        btnCoins10000.Click += (s, e) => AddCoinsHotkey(0x23, "10,000");
        btnCoins50000.Click += (s, e) => AddCoinsHotkey(0x22, "50,000");

        grpCoins.Controls.AddRange(new Control[] { btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000 });

        lblCoinsStatus = new Label { Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cMuted, Location = new Point(12, 92), Size = new Size(448, 22) };
        grpCoins.Controls.Add(lblCoinsStatus);

        // ── Character-switch buttons ─────────────────────────────────────────
        // F1-F10 are intercepted by the trainer and forwarded as F13-F22 to the
        // game.  These buttons call the same forwarding so clicking them works too.

        GroupBox grpChars = new GroupBox
        {
            Font = fBold, ForeColor = cGold,
            Size = new Size(490, 136), Location = new Point(8, 208),
            Text = "Characters"
        };
        tabTrainer.Controls.Add(grpChars);

        string[] charNames = { "Shrek",   "H.Shrek",  "Donkey",  "Donkey2",
                               "PIB",     "Fiona",    "King",    "Mongo",
                               "M woShrek","Mongo" };
        ushort[] charVks   = { 0x7C, 0x7D, 0x7E, 0x7F,
                               0x80, 0x81, 0x82, 0x83,
                               0x84, 0x85 };
        for (int i = 0; i < charNames.Length; i++)
        {
            int ci = i; // capture for closure
            int col = i % 4;
            int row = i / 4;
            var b = new Button
            {
                Text = "F" + (ci + 1) + " " + charNames[i],
                Size = new Size(108, 28),
                Location = new Point(12 + col * 116, 24 + row * 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = cCard,
                ForeColor = cText,
                Font = new Font("Segoe UI", 8.5f)
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = cMuted;
            b.Click += (s, e) =>
            {
                if (!CheckGame()) return;
                IntPtr hwnd = FindGameHwnd();
                if (hwnd == IntPtr.Zero) return;
                if (autoSpawn)
                    SpawnAndSwitch(ci, hwnd);
                else
                    PostKeyToGame(hwnd, charVks[ci]);
            };
            grpChars.Controls.Add(b);
        }

        // ── Auto-spawn toggle ──────────────────────────────────────────────────
        var btnSpawn = new Button
        {
            Text = "Auto-spawn: OFF",
            Size = new Size(228, 28),
            Location = new Point(12 + 2 * 116, 24 + 2 * 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = cRed,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        btnSpawn.FlatAppearance.BorderSize = 0;
        btnSpawn.Click += (s, e) =>
        {
            autoSpawn = !autoSpawn;
            btnSpawn.Text = "Auto-spawn: " + (autoSpawn ? "ON" : "OFF");
            btnSpawn.BackColor = autoSpawn ? cGreen : cRed;
        };
        grpChars.Controls.Add(btnSpawn);

        // Guide
        lblGuide = new Label { Font = new Font("Consolas", 9f), ForeColor = cMuted, Location = new Point(8, 316), Size = new Size(472, 82), BackColor = cCard, Padding = new Padding(12) };
        tabTrainer.Controls.Add(lblGuide);

        // ── Levels tab ───────────────────────────────────────────────────────
        lstLevels = new ListBox { Font = fUI, BackColor = cCard, ForeColor = cText, BorderStyle = BorderStyle.FixedSingle, Location = new Point(8, 8), Size = new Size(472, 280), IntegralHeight = false };
        lstLevels.SelectedIndexChanged += (s, e) => UpdateLevelButtons();
        btnLaunchLevel       = MakeBtn(new Point(8, 302), new Size(228, 42), fBold, cAccent);
        btnLaunchWithTrainer = MakeBtn(new Point(244, 302), new Size(236, 42), fBold, cGreen);
        btnLaunchLevel.Click       += (s, e) => LaunchLevel(false);
        btnLaunchWithTrainer.Click += (s, e) => LaunchLevel(true);
        lblLevelHint = new Label { Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cMuted, Location = new Point(8, 354), Size = new Size(472, 24), TextAlign = ContentAlignment.MiddleCenter };
        tabLevels.Controls.AddRange(new Control[] { lstLevels, btnLaunchLevel, btnLaunchWithTrainer, lblLevelHint });

        // Timer
        loopTimer = new System.Windows.Forms.Timer { Interval = 50 };
        loopTimer.Tick += LoopTick;
        loopTimer.Start();
    }

    Button MakeLangBtn(string t, Point loc)
    {
        var b = new Button { Text = t, Size = new Size(38, 26), Location = loc, FlatStyle = FlatStyle.Flat, ForeColor = Color.White, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
        b.FlatAppearance.BorderSize = 0; b.BackColor = Color.FromArgb(30, 46, 24);
        return b;
    }
    Button MakeBtn(Point loc, Size sz, Font f, Color bg)
    {
        var b = new Button { Size = sz, Location = loc, FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White, Font = f };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    // ─── Language ─────────────────────────────────────────────────────────────

    void UpdateLanguage()
    {
        bool en = lang == "EN";
        lblTitle.Text = en ? "SHREK 2 TRAINER" : "ТРЕЙНЕР ШРЕК 2";
        btnLangEN.BackColor = en ? cAccent : Color.FromArgb(30, 46, 24);
        btnLangRU.BackColor = en ? Color.FromArgb(30, 46, 24) : cAccent;
        tabTrainer.Text = en ? "Trainer"  : "Трейнер";
        tabLevels.Text  = en ? "Levels"   : "Уровни";

        btnNoclip.Text  = en
            ? "Noclip: "    + (noclipEnabled  ? "ENABLED" : "DISABLED")
            : "Сквозь стены: " + (noclipEnabled ? "ВКЛ" : "ВЫКЛ");
        btnGodMode.Text = en
            ? "God Mode: "  + (godModeEnabled ? "ENABLED" : "DISABLED")
            : "Бессмертие: "   + (godModeEnabled ? "ВКЛ" : "ВЫКЛ");

        grpCoins.Text     = en ? "Coins"                                              : "Монеты";
        lblCoinsHint.Text = en ? "One tap = instant AddCoins, no console needed:"      : "Одно нажатие = мгновенно, без консоли:";
        btnCoins100.Text   = "+100";
        btnCoins1000.Text  = en ? "+1,000"  : "+1 000";
        btnCoins10000.Text = en ? "+10,000" : "+10 000";
        btnCoins50000.Text = en ? "+50,000" : "+50 000";
        if (string.IsNullOrEmpty(lblCoinsStatus.Text) || lblCoinsStatus.ForeColor == cMuted)
            lblCoinsStatus.Text = en ? "Click a button while in-level to add coins instantly." : "Нажмите кнопку в уровне, чтобы мгновенно добавить монеты.";

        lblGuide.Text = en
            ? "Hotkeys:\n\n"
            + "  Insert         Toggle Noclip (ghost mode)\n"
            + "  Delete         Disable Noclip (walk mode)\n"
            + "  F12            Toggle God Mode\n"
            + "  F1-F10         Switch character (F9 = Mongo w/o Shrek)\n"
            + "  Auto-spawn     Toggle in trainer UI — if ON, summon + switch\n\n"
            + "Coins are sent via console command (F11).\n"
            + "No keybinds needed — only the trainer can send them.\n\n"
            + "Character switching only works when trainer is active.\n"
            + "The game only sees F13-F22 bindings in DefUser.ini."
            : "Горячие клавиши:\n\n"
            + "  Insert         Вкл/Выкл ноуклип\n"
            + "  Delete         Выключить ноуклип\n"
            + "  F12            Вкл/Выкл бессмертие\n"
            + "  F1-F10         Смена персонажа\n"
            + "  Auto-spawn     Кнопка в трейнере — summon + switch\n\n"
            + "Монеты отправляются через консоль (F11).\n"
            + "Без трейнера монеты не добавить.\n\n"
            + "Смена персонажа и всё остальное — только через трейнер.\n"
            + "В DefUser.ini игра видит только F13-F22.";

        int sel = lstLevels.SelectedIndex;
        lstLevels.Items.Clear();
        foreach (string n in (en ? LevelNamesEN : LevelNamesRU)) lstLevels.Items.Add(n);
        if (sel >= 0 && sel < lstLevels.Items.Count) lstLevels.SelectedIndex = sel;

        btnLaunchLevel.Text       = en ? "Launch Level"     : "Запустить";
        btnLaunchWithTrainer.Text = en ? "Launch + Trainer" : "Запустить + Трейнер";
        lblLevelHint.Text = en ? "Select a level and click a button." : "Выберите уровень и нажмите кнопку.";

        UpdateStatusLabel();
        UpdateLevelButtons();
    }

    void UpdateStatusLabel()
    {
        bool ok = FindGameHwnd() != IntPtr.Zero;
        lblStatus.Text      = lang == "EN"
            ? (ok ? "Status: Game Connected ✓" : "Status: Waiting for game…")
            : (ok ? "Статус: Игра подключена ✓" : "Статус: Ожидание игры…");
        lblStatus.ForeColor = ok ? cAccent : cRed;
    }

    void UpdateLevelButtons()
    {
        bool ok = lstLevels.SelectedIndex >= 0 && gameExe != "" && File.Exists(gameExe);
        btnLaunchLevel.Enabled = btnLaunchWithTrainer.Enabled = ok;
        btnLaunchLevel.BackColor       = ok ? cAccent : Color.FromArgb(48, 56, 44);
        btnLaunchWithTrainer.BackColor = ok ? cGreen  : Color.FromArgb(48, 56, 44);
    }

    bool CheckGame()
    {
        if (FindGameHwnd() != IntPtr.Zero) return true;
        MessageBox.Show(
            lang == "EN" ? "Launch Shrek 2 first!" : "Сначала запустите Шрек 2!",
            "Shrek 2 Trainer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    // ─── Trainer actions ─────────────────────────────────────────────────────

    void ToggleNoclip()
    {
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero) return;
        noclipEnabled = !noclipEnabled;
        PostKeyToGame(hwnd, noclipEnabled ? (ushort)0x2D : (ushort)0x2E);
        if (!noclipEnabled)
        {
            if (noclipShiftDown) { PressKeyUp(0x11); noclipShiftDown = false; }
            if (noclipSpaceDown) { PressKeyUp(0x43); noclipSpaceDown = false; }
        }
        Invoke(new Action(() => { btnNoclip.BackColor = noclipEnabled ? cGreen : cRed; UpdateLanguage(); }));
    }

    void ToggleGodMode()
    {
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero) return;
        godModeEnabled = !godModeEnabled;
        PostKeyToGame(hwnd, 0x7B); // F12
        Invoke(new Action(() => { btnGodMode.BackColor = godModeEnabled ? cGreen : cRed; UpdateLanguage(); }));
    }

    void AddCoinsHotkey(ushort vk, string amountLabel)
    {
        if (!CheckGame()) return;
        lblCoinsStatus.ForeColor = cMuted;
        lblCoinsStatus.Text = lang == "EN" ? "Sending..." : "Отправка...";
        new Thread(() =>
        {
            IntPtr hwnd = FindGameHwnd();
            if (hwnd == IntPtr.Zero) return;
            PostKeyToGame(hwnd, vk);
            Invoke(new Action(() =>
            {
                lblCoinsStatus.ForeColor = cAccent;
                lblCoinsStatus.Text = lang == "EN"
                    ? string.Format("Added {0} coins.", amountLabel)
                    : string.Format("Добавлено {0} монет.", amountLabel);
            }));
        }) { IsBackground = true }.Start();
    }

    // ─── Auto-spawn helpers ───────────────────────────────────────────────────

    void DoConsoleCommand(string cmd)
    {
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero) return;
        PostKeyToGame(hwnd, 0x7A); // F11 = ToggleConsole
        Thread.Sleep(100);
        foreach (char c in cmd.ToLower())
        {
            PostMessage(hwnd, 0x0102, (IntPtr)c, IntPtr.Zero); // WM_CHAR
            Thread.Sleep(15);
        }
        Thread.Sleep(50);
        PostKeyToGame(hwnd, 0x0D); // Enter
        Thread.Sleep(100);
        PostKeyToGame(hwnd, 0x7A); // F11 = close console
    }

    void SpawnAndSwitch(int idx, IntPtr hwnd)
    {
        new Thread(() =>
        {
            string summon = "summon " + CharClasses[idx];
            string swtch  = "SwitchControlToPawn " + CharTags[idx];
            SetForegroundWindow(hwnd);
            Thread.Sleep(80);
            // Open console (F11)
            INPUT[] f11 = new INPUT[2];
            f11[0].type = INPUT_KEYBOARD; f11[0].u.ki.wVk = 0x7A;
            f11[1].type = INPUT_KEYBOARD; f11[1].u.ki.wVk = 0x7A; f11[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(2, f11, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(120);
            // Type summon command via Unicode
            foreach (char c in summon.ToLower())
            {
                INPUT[] inp = new INPUT[2];
                inp[0].type = INPUT_KEYBOARD; inp[0].u.ki.wScan = (ushort)c; inp[0].u.ki.dwFlags = 0x0004;
                inp[1].type = INPUT_KEYBOARD; inp[1].u.ki.wScan = (ushort)c; inp[1].u.ki.dwFlags = 0x0004 | KEYEVENTF_KEYUP;
                SendInput(2, inp, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(15);
            }
            // Enter
            INPUT[] ent = new INPUT[2];
            ent[0].type = INPUT_KEYBOARD; ent[0].u.ki.wVk = 0x0D;
            ent[1].type = INPUT_KEYBOARD; ent[1].u.ki.wVk = 0x0D; ent[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(2, ent, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(120);
            // Type switch command
            foreach (char c in swtch.ToLower())
            {
                INPUT[] inp = new INPUT[2];
                inp[0].type = INPUT_KEYBOARD; inp[0].u.ki.wScan = (ushort)c; inp[0].u.ki.dwFlags = 0x0004;
                inp[1].type = INPUT_KEYBOARD; inp[1].u.ki.wScan = (ushort)c; inp[1].u.ki.dwFlags = 0x0004 | KEYEVENTF_KEYUP;
                SendInput(2, inp, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(15);
            }
            // Enter
            INPUT[] ent2 = new INPUT[2];
            ent2[0].type = INPUT_KEYBOARD; ent2[0].u.ki.wVk = 0x0D;
            ent2[1].type = INPUT_KEYBOARD; ent2[1].u.ki.wVk = 0x0D; ent2[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(2, ent2, Marshal.SizeOf(typeof(INPUT)));
            Thread.Sleep(120);
            // Close console (F11)
            INPUT[] f11c = new INPUT[2];
            f11c[0].type = INPUT_KEYBOARD; f11c[0].u.ki.wVk = 0x7A;
            f11c[1].type = INPUT_KEYBOARD; f11c[1].u.ki.wVk = 0x7A; f11c[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(2, f11c, Marshal.SizeOf(typeof(INPUT)));
        }) { IsBackground = true }.Start();
    }

    // ─── Level launch ─────────────────────────────────────────────────────────

    void LaunchLevel(bool withTrainer)
    {
        int idx = lstLevels.SelectedIndex;
        if (idx < 0 || gameExe == "" || !File.Exists(gameExe)) return;
        ApplyIniBindings(Path.GetDirectoryName(gameExe));
        Process.Start(new ProcessStartInfo { FileName = gameExe, WorkingDirectory = Path.GetDirectoryName(gameExe), Arguments = LevelMaps[idx], UseShellExecute = true });
    }

    void ApplyIniBindings(string sysDir)
    {
        List<string> targets = new List<string>();
        targets.Add(Path.Combine(sysDir, "DefUser.ini"));
        string userIni = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Shrek 2", "User.ini");
        if (File.Exists(userIni)) targets.Add(userIni);

        foreach (string path in targets)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var lines = new List<string>(File.ReadAllLines(path));
                lines.RemoveAll(l => Regex.IsMatch(l, @"^(F\d+|Insert|Delete|Home|End|PageUp|PageDown)="));
                int at = lines.FindIndex(l => l.Trim() == "[Engine.HUD]");
                if (at < 0) at = lines.Count;
                lines.InsertRange(at, Bindings);
                File.WriteAllLines(path, lines.ToArray());
            }
            catch { }
        }
    }

    // ─── Main loop ───────────────────────────────────────────────────────────

    // VK codes for F1–F10 and their mapped targets F13–F22
    static readonly ushort[] FkVkCodes   = { 0x70, 0x71, 0x72, 0x73, 0x74,
                                             0x75, 0x76, 0x77, 0x78, 0x79 };
    static readonly ushort[] FkTargetVks = { 0x7C, 0x7D, 0x7E, 0x7F, 0x80,
                                             0x81, 0x82, 0x83, 0x84, 0x85 };

    void LoopTick(object sender, EventArgs e)
    {
        UpdateStatusLabel();
        IntPtr hwnd = FindGameHwnd();
        if (hwnd == IntPtr.Zero) return;

        bool ins = (GetAsyncKeyState(0x2D) & 0x8000) != 0;
        if (ins && !insertPrev)
        {
            noclipEnabled = !noclipEnabled;
            btnNoclip.BackColor = noclipEnabled ? cGreen : cRed;
            UpdateLanguage();
            PostKeyToGame(hwnd, 0x2D);
        }
        insertPrev = ins;

        bool del = (GetAsyncKeyState(0x2E) & 0x8000) != 0;
        if (del && !deletePrev && noclipEnabled)
        {
            noclipEnabled = false;
            btnNoclip.BackColor = cRed;
            UpdateLanguage();
            PostKeyToGame(hwnd, 0x2E);
        }
        deletePrev = del;

        bool f12 = (GetAsyncKeyState(0x7B) & 0x8000) != 0;
        if (f12 && !f12Prev)
        {
            godModeEnabled = !godModeEnabled;
            btnGodMode.BackColor = godModeEnabled ? cGreen : cRed;
            UpdateLanguage();
            PostKeyToGame(hwnd, 0x7B);
        }
        f12Prev = f12;

        // F1–F10 interception: trainer posts the mapped F13–F22 so the game
        // never sees raw F1–F10.  The game's DefUser.ini only has bindings
        // for F13-F22, not F1-F10.
        for (int i = 0; i < 10; i++)
        {
            bool pressed = (GetAsyncKeyState(FkVkCodes[i]) & 0x8000) != 0;
            if (pressed && !fKeyPrev[i])
            {
                if (autoSpawn)
                    SpawnAndSwitch(i, hwnd);
                else
                    PostKeyToGame(hwnd, FkTargetVks[i]);
            }
            fKeyPrev[i] = pressed;
        }

        if (noclipEnabled && GetForegroundWindow() == hwnd)
        {
            bool sh = (GetAsyncKeyState(0x10) & 0x8000) != 0;
            if (sh && !noclipShiftDown) { PressKeyDown(0x11); noclipShiftDown = true; }
            else if (!sh && noclipShiftDown) { PressKeyUp(0x11); noclipShiftDown = false; }

            bool sp = (GetAsyncKeyState(0x20) & 0x8000) != 0;
            if (sp && !noclipSpaceDown) { PressKeyDown(0x43); noclipSpaceDown = true; }
            else if (!sp && noclipSpaceDown) { PressKeyUp(0x43); noclipSpaceDown = false; }
        }
    }

    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new TrainerForm());
    }
}