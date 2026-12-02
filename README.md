# Clawd 🦀 — بوت مبكسل لـ Claude Code على سطح المكتب

بوت صغير بيمشي فوق شريط المهام بويندوز، وبيتابع جلسات Claude Code: بيوريك إذا Claude عم يشتغل، أو ناطر موافقتك أو عنده سؤال، أو خلّص، مع حدود الخطة والتوكنات.

> مشروع شخصي غير رسمي، ما إله علاقة بـ Anthropic.

## شو بيعمل

- **حالة Claude:** فقاعة «عم اشتغل…» مع المشروع والموديل والوقت، واحتفال لما يخلص. لما يكون في سؤال بيوريك نص السؤال وخياراته، ولما بدو موافقة بيوريك الأمر نفسه.
- **بوت واحد لكل الجلسات:** كبسة على جلسة بالبطاقة، أو على فقاعتها، بتجيب نافذتها لقدّام (الطرفية أو VS Code أو Claude Desktop).
- **حدود الخطة والاستهلاك:** حد الـ 5 ساعات والحد الأسبوعي، وتوكنات اليوم، وآخر ٧ أيام، وتوزيعها حسب الموديل.
- **ملخص اليوم وصفحة الأسبوع:** كم مهمة خلصت، ووقت الشغل على كل مشروع.
- **شخصية:** مزاج (سعادة، طاقة، شبع)، ٦ أوضاع، مستويات وخبرة، وأيام متتالية.
- **حركات:**
  - مشي وركض ورقص وطابات وقراءة.
  - بيمشي على النوافذ وبيتسلّق أطراف الشاشة.
  - قهوة الصبح، وطاقية نوم بالليل.
  - ألعاب: طابة، وكوكيز بتسحبها لعنده.
- **تركيز:** مؤقت بومودورو، وتذكير بالاستراحة.
- **الشكل:** ٧ ألوان، و٨ إكسسوارات، وأصوات 8-bit خاصة فيه، وإعدادات غامقة بالعربي.

## التنصيب

**الأسهل:** نزّل `ClawdPet-Setup.exe` من صفحة Releases، أو ابنيه بنفسك (تحت)، وشغّله.

المنصّب بيعمل هالشي:
1. بينسخ البرنامج لـ `%LOCALAPPDATA%\ClawdPet`.
2. بيضيف hooks و statusLine لـ `~/.claude/settings.json`، مع نسخة احتياطية `settings.json.bak-clawdpet`.
3. بيخلّيه يشتغل مع ويندوز.

**الإزالة:**

```powershell
& "$env:LOCALAPPDATA\ClawdPet\ClawdPet.exe" uninstall
```

## البناء

ما بيحتاج أي شي غير ويندوز. بيتبنى بـ `csc.exe` اللي جاي مع .NET Framework 4:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

بيطلع `ClawdPet.exe`. إذا سمّيت نسخة منه `ClawdPet-Setup.exe`، بتشتغل كمنصّب.

## أوامر

| الأمر | شو بيعمل |
|---|---|
| `ClawdPet.exe` | بيشغّل البوت، أو بيفتح الإعدادات إذا كان شغّال |
| `ClawdPet.exe install` / `uninstall` | تنصيب / إزالة |
| `ClawdPet.exe quit` | إغلاق |
| `ClawdPet.exe do dance` | حركة (`jump`، `juggle`، `climb`، `coffee`، `ball`، `cookie`، `summary`…) |
| `ClawdPet.exe pomo` | مؤقت تركيز |
| `ClawdPet.exe hook` | مدخل الـ hooks (Claude Code بيستعمله) |
| `ClawdPet.exe statusline` | مدخل الـ status line (حدود الخطة) |

## كيف بيشتغل

- **hooks:** Claude Code بيشغّل `ClawdPet.exe hook` مع كل حدث: `UserPromptSubmit`، `PreToolUse`، `PostToolUse`، `Notification`، `Stop`، `SessionEnd`. البرنامج بيكتب حالة كل جلسة بملف صغير بـ `%LOCALAPPDATA%\ClawdPet\sessions`.
- **حدود الخطة:** بتوصل من `statusLine`، وهي بتشتغل بس مع Claude Code بالطرفية.
- **التوكنات والموديل:** بتنقرا من ملفات المحادثات بـ `~/.claude/projects`.

## الملفات

| الملف | المحتوى |
|---|---|
| `src/Program.cs` | نقطة البداية والأوامر |
| `src/Hooks.cs` | الـ hooks، وتنصيبها، وإيجاد نافذة الجلسة |
| `src/Pet.cs` | البوت: الحركة، والمزاج، والفيزياء، والقائمة |
| `src/PetExtras.cs` | الخبرة، والأيام المتتالية، والبومودورو، والتذكيرات، والأيقونات |
| `src/Features.cs` | النوافذ، والتسلّق، والألعاب، والتاريخ، والملخص |
| `src/Popups.cs` | الرسم الناعم والفقاعات والبطاقة |
| `src/Sprite.cs` | رسم البكسل: الألوان والإكسسوارات والأغراض |
| `src/Usage.cs` | التوكنات، والموديلات، وحدود الخطة |
| `src/Sfx.cs` | الأصوات 8-bit |
| `src/Settings.cs`، `src/Ui.cs` | شاشة الإعدادات والعناصر الغامقة |
| `src/Config.cs` | الإعدادات والحفظ |
| `src/Installer.cs` | المنصّب |

---

**English:** Clawd is a pixel desktop pet for Windows that tracks Claude Code sessions through hooks. It shows working, waiting, question and done states, plan limits, token usage, a daily summary and more. It builds with the C# compiler that ships with Windows (`build.ps1`), and installs by running `ClawdPet-Setup.exe`. Unofficial fan project, not affiliated with Anthropic.
