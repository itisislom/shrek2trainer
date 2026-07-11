
<p align="center">
  <img src="https://github.com/itisislom/shrek2trainer/raw/main/assets/logo.svg" alt="Shrek 2 Trainer" width="200"/>
</p>

<h1 align="center">🟢 SHREK 2 TRAINER 🟤</h1>

<p align="center">
  <strong>The ultimate trainer for Shrek 2 (2004) — Unreal Engine 2.5</strong>
  <br/>
  <em>by <a href="https://github.com/itisislom">itisislom</a></em>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/platform-Windows-blue" alt="Platform"/>
  <img src="https://img.shields.io/badge/language-C%23-brightgreen" alt="Language"/>
  <img src="https://img.shields.io/badge/license-MIT-green" alt="License"/>
  <img src="https://img.shields.io/badge/game-Shrek%202%20(2004)-success" alt="Game"/>
</p>

---

## 🌟 Features

| Feature               | Key            | Description                                      |
|-----------------------|----------------|--------------------------------------------------|
| 🧊 **Noclip**         | `Insert` / `Delete` | Walk through walls (ghost mode)              |
| 👑 **God Mode**       | `F12`          | Become invincible                                |
| 🪙 **Add 999 Coins**  | `PageUp`       | Adds 999 coins instantly                         |
| 🎮 **Set Custom Coins** | GUI Button   | Enter any coin amount via the trainer UI         |
| 👥 **Switch Character** | `F1`–`F10`   | Switch between Shrek, Donkey, PIB, Fiona, etc.   |
| 🗺 **Launch Any Level** | GUI         | Select and launch any level with one click       |
| 🌍 **Bilingual**      | EN / RU        | English and Russian interface                    |

---

## 🎮 How to Use

1. **Download** the latest `Shrek2Trainer.exe` from [Releases](https://github.com/itisislom/shrek2trainer/releases)
2. **Extract** to your `Shrek 2` game folder
3. **Launch** `Shrek2Trainer.exe` **as Administrator**
4. **Start** the game via the trainer's **Launch + Trainer** button (this applies keybindings automatically)
5. **Enjoy!** All hotkeys work in-game

> **⚠️ Important:** The trainer must be run as Administrator to send keys to the game process.

### Coin System (How It Works)

Unlike many trainers, this one doesn't rely on unreliable memory scanning. Instead, it leverages the game's own `AddCoins` exec function through Unreal Engine's input binding system — the same way `F12=god` works in the `.ini` file. This is **100% reliable** and game-version independent.

```
exec function AddCoins(int H)
{
    if(Level.PlayerHeroActor == none) return;
    KWPawn(Level.InventoryCarrierPawn).AddToInventoryCollection(Class'SHGame.CoinCollection', H);
}
```

---

## 🔧 Building from Source

```bash
# Clone the repo
git clone https://github.com/itisislom/shrek2trainer.git
cd shrek2trainer

# Compile with PowerShell
Add-Type -ReferencedAssemblies "System.Windows.Forms","System.Drawing" `
  -OutputAssembly "Shrek2Trainer.exe" `
  -OutputType WindowsApplication `
  -Path "src\trainer.cs"
```

**Requirements:**
- Windows with .NET Framework (built-in)
- No external dependencies — pure C# WinForms

---

## 📁 Repository Structure

```
shrek2trainer/
├── src/
│   └── trainer.cs          # Full source code (C# WinForms)
├── assets/
│   └── logo.svg            # Project logo
├── Shrek2Trainer.exe        # Pre-compiled binary
└── README.md                # This file
```

---

## 📜 License

MIT © 2026 [itisislom](https://github.com/itisislom)

---

## 🧑‍💻 Author

**Islom Sadriddinov** (@itisislom)  
First-ever fully featured trainer for Shrek 2 (2004).  
Built with dedication, litres of coffee, and a deep love for this childhood classic.

<p align="center">
  <sub>Shrek 2 © 2004 DreamWorks Animation / Activision. This trainer is a fan project and is not affiliated with the original developers.</sub>
</p>

---

## 🇷🇺 Русская версия

<h2 align="center">🟢 ШРЕК 2 ТРЕЙНЕР 🟤</h2>

<p align="center">
  <strong>Лучший трейнер для игры Shrek 2 (2004)</strong>
</p>

### Возможности

| Функция               | Клавиша        | Описание                                      |
|-----------------------|----------------|-----------------------------------------------|
| 🧊 **Ноуклип**        | `Insert` / `Delete` | Хождение сквозь стены                   |
| 👑 **Бессмертие**     | `F12`          | Неуязвимость                                  |
| 🪙 **Монеты +999**    | `PageUp`       | Мгновенно добавляет 999 монет                 |
| 🎮 **Свои монеты**    | Кнопка         | Введите любое количество через интерфейс      |
| 👥 **Смена героя**    | `F1`–`F10`     | Шрек, Осёл, Кот в сапогах, Фиона и другие     |
| 🗺 **Любой уровень**  | Интерфейс      | Запуск любого уровня в один клик              |
| 🌍 **Два языка**      | EN / RU        | Русский и английский интерфейс                |

### Как пользоваться

1. **Скачай** `Shrek2Trainer.exe` из [Releases](https://github.com/itisislom/shrek2trainer/releases)
2. **Положи** в папку с игрой Shrek 2
3. **Запусти** `Shrek2Trainer.exe` **от имени Администратора**
4. **Запусти игру** через кнопку **Launch + Trainer** в трейнере
5. **Пользуйся!**

> **⚠️ Важно:** Трейнер должен быть запущен от Администратора.

### Система монет (как это работает)

Вместо ненадёжного сканирования памяти трейнер использует родную функцию `AddCoins` движка Unreal Engine через систему биндингов `.ini` — точно так же, как работает `F12=god`. Это **100% надёжно** и не зависит от версии игры.

### Лицензия

MIT © 2026 itisislom

### Автор

**Islom Sadriddinov** (@itisislom)  
Первый в мире полноценный трейнер для Shrek 2 (2004).  
Создан с душой, любовью к этой классике детства и чашками кофе.

---

<p align="center">
  <sub>Shrek 2 © 2004 DreamWorks Animation / Activision. Трейнер является фанатским проектом и не аффилирован с оригинальными разработчиками.</sub>
</p>
