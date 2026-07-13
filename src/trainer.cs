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
    const uint WM_CHAR         = 0x0102;

    // ─── Key helpers ─────────────────────────────────────────────────────────

    static void PressKeyDown(ushort vk) { INPUT[] i = new INPUT[1]; i[0].type = INPUT_KEYBOARD; i[0].u.ki.wVk = vk; SendInput(1, i, Marshal.SizeOf(typeof(INPUT))); }
    static void PressKeyUp  (ushort vk) { INPUT[] i = new INPUT[1]; i[0].type = INPUT_KEYBOARD; i[0].u.ki.wVk = vk; i[0].u.ki.dwFlags = KEYEVENTF_KEYUP; SendInput(1, i, Marshal.SizeOf(typeof(INPUT))); }

    static void PostKeyToGame(IntPtr hwnd, ushort vk)
    {
        PostMessage(hwnd, WM_KEYDOWN, (IntPtr)vk, IntPtr.Zero);
        Thread.Sleep(60);
        PostMessage(hwnd, WM_KEYUP,   (IntPtr)vk, IntPtr.Zero);
    }

    static readonly object consoleLock = new object();

    static void ExecGameCommand(IntPtr hwnd, string command)
    {
        lock (consoleLock)
        {
            // Bring game window to foreground so SendInput reaches it
            SetForegroundWindow(hwnd);
            Thread.Sleep(80);

            // Open console via SendInput (UE2 requires real hardware-level input for console)
            PressKeyDown(0xC0); // Tilde ~
            Thread.Sleep(150);
            PressKeyUp(0xC0);
            Thread.Sleep(350);

            // Type command character by character via WM_CHAR (works without focus for text)
            foreach (char c in command)
            {
                PostMessage(hwnd, WM_CHAR, (IntPtr)c, IntPtr.Zero);
                Thread.Sleep(25);
            }
            Thread.Sleep(80);

            // Press Enter to execute via SendInput
            PressKeyDown(0x0D);
            Thread.Sleep(80);
            PressKeyUp(0x0D);
            Thread.Sleep(300);

            // Close console
            PressKeyDown(0xC0);
            Thread.Sleep(100);
            PressKeyUp(0xC0);
        }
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
        "PageDown=AddCoins 50000",
        "ScrollLock=ToggleVisibility",
        "NumLock=ToggleHud",
        "GreySlash=summon SHGame.CoinStack",
        "GreyStar=summon SHGame.PIB"
    };

    static readonly string[] PawnNames = {
        "shrek", "humanshrek", "donkey", "donkey",
        "pib", "fiona", "king", "MONGO",
        "MONGOWITHOUTSHREK", "MONGO"
    };

    // ─── State ────────────────────────────────────────────────────────────────

    bool noclipEnabled, godModeEnabled, noclipShiftDown, noclipSpaceDown;
    bool insertPrev, deletePrev, f12Prev;
    bool[] fKeyPrev = new bool[10];
    bool[] customPrev = new bool[20];
    DateTime lastGodModeRefresh = DateTime.MinValue;
    string lang = "EN";
    string gameDir, gameExe;

    // ─── Controls ─────────────────────────────────────────────────────────────

    Label   lblTitle, lblAuthor, lblStatus;
    Button  btnLangEN, btnLangRU;
    TabControl tabs;
    TabPage tabTrainer, tabExtra, tabLevels;

    Button  btnNoclip, btnGodMode;

    GroupBox grpCoins;
    Label   lblCoinsHint, lblCoinsStatus;
    Button  btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000;

    Label   lblGuide;
    ListBox lstLevels;
    Button  btnLaunchLevel, btnLaunchWithTrainer;
    Label   lblLevelHint;
    System.Windows.Forms.Timer loopTimer;

    // Extra Tab Controls
    GroupBox grpExtraFuncs;
    Button btnExtraHud, btnExtraCoins, btnExtraPib, btnExtraInvis;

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
        string exeDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
        gameDir = exeDir;
        string probe = Path.Combine(gameDir, "System", "game.exe");
        if (!File.Exists(probe))
        {
            gameDir = Path.GetDirectoryName(exeDir);
            probe = Path.Combine(gameDir, "System", "game.exe");
        }
        if (!File.Exists(probe)) gameDir = exeDir;
        gameExe = Path.Combine(gameDir, "System", "game.exe");
        if (!File.Exists(gameExe)) gameExe = "";

        try
        {
            string culture = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToUpper();
            lang = (culture == "RU" || culture == "BE" || culture == "UK" || culture == "KK") ? "RU" : "EN";
        }
        catch { }

        InitializeComponent();
        UpdateLanguage();
        string sysDir = Path.Combine(gameDir, "System");
        if (Directory.Exists(sysDir)) ApplyIniBindings(sysDir);
        ShowFirstLaunchesPopup();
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

        Panel pnlDivider = new Panel { Size = new Size(520, 3), Location = new Point(0, 64), BackColor = cGold };
        Controls.Add(pnlDivider);

        lblStatus = new Label { Font = fBold, ForeColor = cRed, Location = new Point(16, 74), Size = new Size(488, 24) };
        Controls.Add(lblStatus);

        tabs = new TabControl { Location = new Point(12, 104), Size = new Size(490, 432), Font = fUI };
        tabTrainer = new TabPage { BackColor = cBg };
        tabExtra   = new TabPage { BackColor = cBg };
        tabLevels  = new TabPage { BackColor = cBg };
        tabs.Controls.AddRange(new Control[] { tabTrainer, tabExtra, tabLevels });
        Controls.Add(tabs);

        // ── Trainer tab ──────────────────────────────────────────────────────

        btnNoclip  = MakeBtn(new Point(8, 12), new Size(222, 50), fBold, cRed);
        btnNoclip.Click  += (s, e) => { if (!CheckGame()) return; new Thread(ToggleNoclip) { IsBackground = true }.Start(); };
        btnGodMode = MakeBtn(new Point(242, 12), new Size(222, 50), fBold, cRed);
        btnGodMode.Click += (s, e) => { if (!CheckGame()) return; new Thread(ToggleGodMode) { IsBackground = true }.Start(); };
        tabTrainer.Controls.AddRange(new Control[] { btnNoclip, btnGodMode });

        // ── Coins group ──────────────────────────────────────────────────────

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

        btnCoins100.Click   += (s, e) => AddCoinsHotkey(100, "100");
        btnCoins1000.Click  += (s, e) => AddCoinsHotkey(1000, "1,000");
        btnCoins10000.Click += (s, e) => AddCoinsHotkey(10000, "10,000");
        btnCoins50000.Click += (s, e) => AddCoinsHotkey(50000, "50,000");

        grpCoins.Controls.AddRange(new Control[] { btnCoins100, btnCoins1000, btnCoins10000, btnCoins50000 });

        lblCoinsStatus = new Label { Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cMuted, Location = new Point(12, 92), Size = new Size(448, 22) };
        grpCoins.Controls.Add(lblCoinsStatus);

        // ── Character-switch buttons ─────────────────────────────────────────

        GroupBox grpChars = new GroupBox
        {
            Font = fBold, ForeColor = cGold,
            Size = new Size(472, 136), Location = new Point(8, 208),
            Text = "Characters"
        };
        tabTrainer.Controls.Add(grpChars);

        string[] charNames = { "Shrek",   "H.Shrek",  "Donkey",  "Donkey2",
                               "PIB",     "Fiona",    "King",    "Mongo",
                               "M woShrek","Mongo" };
        for (int i = 0; i < charNames.Length; i++)
        {
            int ci = i;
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
                if (hwnd != IntPtr.Zero)
                {
                    ushort targetVk = (ushort)(0x7C + ci);
                    new Thread(() => PostKeyToGame(hwnd, targetVk)) { IsBackground = true }.Start();
                }
            };
            grpChars.Controls.Add(b);
        }

        // Guide
        lblGuide = new Label { Font = new Font("Consolas", 9f), ForeColor = cMuted, Location = new Point(8, 316), Size = new Size(472, 82), BackColor = cCard, Padding = new Padding(12) };
        tabTrainer.Controls.Add(lblGuide);
        // ── Extra tab layout ─────────────────────────────────────────────────
        grpExtraFuncs = new GroupBox { Font = fBold, ForeColor = cGold, Size = new Size(472, 380), Location = new Point(8, 8) };
        
        btnExtraHud   = MakeBtn(new Point(16, 32),  new Size(216, 50), new Font("Segoe UI", 10f, FontStyle.Bold), cCard);
        btnExtraCoins = MakeBtn(new Point(240, 32), new Size(216, 50), new Font("Segoe UI", 10f, FontStyle.Bold), cCard);
        btnExtraPib   = MakeBtn(new Point(16, 100), new Size(216, 50), new Font("Segoe UI", 10f, FontStyle.Bold), cCard);
        btnExtraInvis = MakeBtn(new Point(240, 100), new Size(216, 50), new Font("Segoe UI", 10f, FontStyle.Bold), cCard);

        foreach (Button b in new[] { btnExtraHud, btnExtraCoins, btnExtraPib, btnExtraInvis })
        {
            b.ForeColor = cText;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = cMuted;
        }

        btnExtraHud.Click += (s, e) =>
        {
            if (!CheckGame()) return;
            IntPtr hwnd = FindGameHwnd();
            if (hwnd != IntPtr.Zero)
            {
                new Thread(() => PostKeyToGame(hwnd, 0x90)) { IsBackground = true }.Start(); // NumLock
            }
        };

        btnExtraCoins.Click += (s, e) =>
        {
            if (!CheckGame()) return;
            IntPtr hwnd = FindGameHwnd();
            if (hwnd != IntPtr.Zero)
            {
                new Thread(() => PostKeyToGame(hwnd, 0x6F)) { IsBackground = true }.Start(); // Num /
            }
        };

        btnExtraPib.Click += (s, e) =>
        {
            if (!CheckGame()) return;
            IntPtr hwnd = FindGameHwnd();
            if (hwnd != IntPtr.Zero)
            {
                new Thread(() => PostKeyToGame(hwnd, 0x6A)) { IsBackground = true }.Start(); // Num *
            }
        };

        btnExtraInvis.Click += (s, e) =>
        {
            if (!CheckGame()) return;
            IntPtr hwnd = FindGameHwnd();
            if (hwnd != IntPtr.Zero)
            {
                new Thread(() => PostKeyToGame(hwnd, 0x91)) { IsBackground = true }.Start(); // ScrollLock
            }
        };

        grpExtraFuncs.Controls.AddRange(new Control[] { btnExtraHud, btnExtraCoins, btnExtraPib, btnExtraInvis });
        tabExtra.Controls.Add(grpExtraFuncs);
        // ── Levels tab ───────────────────────────────────────────────────────
        lstLevels = new ListBox { Font = fUI, BackColor = cCard, ForeColor = cText, BorderStyle = BorderStyle.FixedSingle, Location = new Point(8, 8), Size = new Size(472, 280), IntegralHeight = false };
        lstLevels.SelectedIndexChanged += (s, e) => UpdateLevelButtons();
        btnLaunchLevel       = MakeBtn(new Point(8, 302), new Size(228, 42), fBold, cAccent);
        btnLaunchWithTrainer = MakeBtn(new Point(244, 302), new Size(236, 42), fBold, cGreen);
        btnLaunchLevel.Click       += (s, e) => LaunchLevel(false);
        btnLaunchWithTrainer.Click += (s, e) => LaunchLevel(true);
        lblLevelHint = new Label { Font = new Font("Segoe UI Italic", 8.5f), ForeColor = cMuted, Location = new Point(8, 354), Size = new Size(472, 24), TextAlign = ContentAlignment.MiddleCenter };
        tabLevels.Controls.AddRange(new Control[] { lstLevels, btnLaunchLevel, btnLaunchWithTrainer, lblLevelHint });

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
        tabExtra.Text   = en ? "Extra" : "Доп. Функции";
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
            ? "Hotkeys:\n"
            + "  Insert          Toggle Noclip (ghost mode)\n"
            + "  Delete          Disable Noclip (walk mode)\n"
            + "  F1-F10          Switch character (F9 = Mongo w/o Shrek)\n"
            + "  F12             Toggle God Mode\n"
            + "  ScrollLock      Invisibility (Toggle visibility)\n"
            + "  NumLock         Toggle HUD\n"
            + "  Num /           Spawn Coins\n"
            + "  Num *           Spawn Playable Puss in Boots"
            : "Горячие клавиши:\n"
            + "  Insert          Вкл/Выкл ноуклип\n"
            + "  Delete          Выключить ноуклип\n"
            + "  F1-F10          Смена персонажа\n"
            + "  F12             Вкл/Выкл бессмертие\n"
            + "  ScrollLock      Невидимость (Невидимка)\n"
            + "  NumLock         Скрыть интерфейс\n"
            + "  Num /           Спавн монет\n"
            + "  Num *           Спавн Кота в Сапогах (играбельный)";

        int sel = lstLevels.SelectedIndex;
        lstLevels.Items.Clear();
        foreach (string n in (en ? LevelNamesEN : LevelNamesRU)) lstLevels.Items.Add(n);
        if (sel >= 0 && sel < lstLevels.Items.Count) lstLevels.SelectedIndex = sel;

        btnLaunchLevel.Text       = en ? "Launch Level"     : "Запустить";
        btnLaunchWithTrainer.Text = en ? "Launch + Trainer" : "Запустить + Трейнер";
        lblLevelHint.Text = en ? "Select a level and click a button." : "Выберите уровень и нажмите кнопку.";

        grpExtraFuncs.Text = en ? "Extra Functions" : "Дополнительные функции";
        btnExtraHud.Text   = en ? "Toggle HUD [NumLock]" : "Скрыть интерфейс [NumLock]";
        btnExtraCoins.Text = en ? "Spawn Coins [Num /]" : "Спавн монет [Num /]";
        btnExtraPib.Text   = en ? "Spawn Playable Puss in Boots [Num *]" : "Спавн Кота в Сапогах (играбельный) [Num *]";
        btnExtraInvis.Text = en ? "Invisibility [ScrollLock]" : "Невидимость [ScrollLock]";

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
        new Thread(() => PostKeyToGame(hwnd, noclipEnabled ? (ushort)0x2D : (ushort)0x2E)) { IsBackground = true }.Start();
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
        new Thread(() => PostKeyToGame(hwnd, 0x7B)) { IsBackground = true }.Start();
        Invoke(new Action(() => { btnGodMode.BackColor = godModeEnabled ? cGreen : cRed; UpdateLanguage(); }));
    }

    void RunFunCommand(string command)
    {
        if (!CheckGame()) return;
        new Thread(() =>
        {
            IntPtr hwnd = FindGameHwnd();
            if (hwnd != IntPtr.Zero)
            {
                ExecGameCommand(hwnd, command);
            }
        }) { IsBackground = true }.Start();
    }

    void AddCoinsHotkey(int amount, string amountLabel)
    {
        if (!CheckGame()) return;
        lblCoinsStatus.ForeColor = cMuted;
        lblCoinsStatus.Text = lang == "EN" ? "Sending..." : "Отправка...";
        
        ushort vk = 0;
        if (amount == 100) vk = 0x24; // Home
        else if (amount == 1000) vk = 0x21; // PageUp
        else if (amount == 10000) vk = 0x23; // End
        else if (amount == 50000) vk = 0x22; // PageDown

        if (vk != 0)
        {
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
                lines.RemoveAll(l => Regex.IsMatch(l, @"^(F\d+|Insert|Delete|Home|End|PageUp|PageDown|ScrollLock|NumLock|GreyStar|GreySlash|GreyPlus|GreyMinus|Separator|PrintScrn|Help|Select|Print|Execute|Cancel|Pause|Backspace|Tab|Clear|NumPad\d)=", RegexOptions.IgnoreCase));
                int at = lines.FindIndex(l => l.Trim() == "[Engine.HUD]");
                if (at < 0) at = lines.Count;
                lines.InsertRange(at, Bindings);
                EnsureConsoleEnabled(lines);
                File.WriteAllLines(path, lines.ToArray());
            }
            catch { }
        }
    }

    static void EnsureConsoleEnabled(List<string> lines)
    {
        int consoleSectionIdx = lines.FindIndex(l => l.Trim().Equals("[Engine.Console]", StringComparison.OrdinalIgnoreCase));
        if (consoleSectionIdx < 0)
        {
            lines.Add("[Engine.Console]");
            lines.Add("ConsoleKey=Tilde");
            lines.Add("bAllowConsole=True");
            lines.Add("ConsolePlayerMenu=True");
        }
        else
        {
            bool hasConsoleKey = false;
            bool hasAllowConsole = false;
            int insertPos = consoleSectionIdx + 1;
            
            for (int i = consoleSectionIdx + 1; i < lines.Count; i++)
            {
                string trimLine = lines[i].Trim();
                if (trimLine.StartsWith("["))
                {
                    insertPos = i;
                    break;
                }
                if (trimLine.StartsWith("ConsoleKey=", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "ConsoleKey=Tilde";
                    hasConsoleKey = true;
                }
                else if (trimLine.StartsWith("bAllowConsole=", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "bAllowConsole=True";
                    hasAllowConsole = true;
                }
                if (i == lines.Count - 1)
                {
                    insertPos = lines.Count;
                }
            }
            
            if (!hasAllowConsole)
            {
                lines.Insert(insertPos, "bAllowConsole=True");
                insertPos++;
            }
            if (!hasConsoleKey)
            {
                lines.Insert(insertPos, "ConsoleKey=Tilde");
            }
        }
    }

    void ShowFirstLaunchesPopup()
    {
        string runCountPath = Path.Combine(gameDir, "trainer_runs.dat");
        int runCount = 0;
        try
        {
            if (File.Exists(runCountPath))
            {
                string text = File.ReadAllText(runCountPath);
                int.TryParse(text.Trim(), out runCount);
            }
        }
        catch { }

        if (runCount < 3)
        {
            string title = lang == "RU" ? "Внимание!" : "Attention!";
            string msg = lang == "RU" 
                ? "Внимание!\nЗапускайте игру через вкладку «Уровни» (нажмите кнопку «Запустить + Трейнер»), чтобы все горячие клавиши и функции работали корректно. После запуска уровня можете играть сколько хотите!\n\n(Это сообщение будет показано еще " + (2 - runCount) + " раз(а).)"
                : "Attention!\nLaunch the game using the 'Levels' tab (click 'Launch + Trainer') to ensure all hotkeys and features work correctly. After launching a level, you can play as much as you want!\n\n(This message will be shown " + (2 - runCount) + " more time(s).)";
            MessageBox.Show(msg, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            
            try
            {
                File.WriteAllText(runCountPath, (runCount + 1).ToString());
            }
            catch { }
        }
    }

    // ─── Main loop ───────────────────────────────────────────────────────────

    static readonly ushort[] FkVkCodes   = { 0x70, 0x71, 0x72, 0x73, 0x74,
                                             0x75, 0x76, 0x77, 0x78, 0x79 };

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
        }
        insertPrev = ins;

        bool del = (GetAsyncKeyState(0x2E) & 0x8000) != 0;
        if (del && !deletePrev && noclipEnabled)
        {
            noclipEnabled = false;
            btnNoclip.BackColor = cRed;
            UpdateLanguage();
        }
        deletePrev = del;

        bool f12 = (GetAsyncKeyState(0x7B) & 0x8000) != 0;
        if (f12 && !f12Prev)
        {
            godModeEnabled = !godModeEnabled;
            btnGodMode.BackColor = godModeEnabled ? cGreen : cRed;
            UpdateLanguage();
        }
        f12Prev = f12;

        // F1–F10 interception: trainer posts the mapped F13–F22 so the game
        // never sees raw F1–F10. The game's DefUser.ini only has bindings
        // for F13-F22, not F1-F10.
        for (int i = 0; i < 10; i++)
        {
            bool pressed = (GetAsyncKeyState(FkVkCodes[i]) & 0x8000) != 0;
            if (pressed && !fKeyPrev[i])
            {
                ushort targetVk = (ushort)(0x7C + i);
                new Thread(() => PostKeyToGame(hwnd, targetVk)) { IsBackground = true }.Start();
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
