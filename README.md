# Flpex

Flpex is an unofficial Windows desktop utility for inspecting FL Studio (`.flp`) projects, locating referenced audio samples (on disk or inside `.zip` / `.rar` archives), extracting samples safely, and analyzing sample-pack usage across multiple projects.

Flpex is **not a replacement for FL Studio**. It is a read-only inspection and sample-extraction tool; it does not create or modify `.flp` project files.

> **Notice:** Flpex is strictly a personal utility built to extract and locate audio sample references from `.flp` files and help free up disk space by identifying unused sample packs. There is **no reverse engineering** of FL Studio involved—it only reads standard sample file path strings stored in `.flp` files.

![Flpex Main UI](Doc/Screenshot/Main%20ui.jpg)

## Unofficial Project Disclaimer

Flpex is an independent, unofficial tool. It is not affiliated with, endorsed by, or sponsored by Image-Line or FL Studio. FL Studio and related names and marks belong to their respective owners. This project does not include or redistribute FL Studio.

## Features

- **Project & Archive Loading (Drag-and-Drop or File Picker)**
  - Load individual or multiple `.flp` projects, `.zip` / `.rar` archives (including nested `.zip` packages inside `.rar`), or project folders.
  - Combine loose `.flp` files with `.zip` / `.rar` archives in the main view to inspect all projects and resolve samples across both disk and archives.
- **Sample Status & Archive Detection**
  - Displays green/red availability dots alongside `FLP`, `ZIP`, and `RAR` source badges to show whether each sample exists on disk or inside an archive.
  - Copy any sample's filename directly to the clipboard with the row copy button.
  - Search/filter samples by path, filename, or project name.
- **Safe Copy-Only Extraction**
  - Extract a single sample (`Extract`) or all available samples (`Extract All`) into `Extract\<ProjectName>\` next to the executable, including samples stored inside `.zip` or `.rar` archives.
  - Source files are never modified, moved, or deleted, and existing destination files are never overwritten.
  - Generates per-project extraction reports (`flp_report.txt`) in the extracted project folder.
- **Bulk Info & Sample Pack Analytics**
  - Load multiple projects in **Bulk Info** to inspect total sample sizes, export bulk reports (`Bulk Info\bulk_report_*.txt`), and analyze sample-pack folder usage (`Sample Packs Info`).
  - Visualize pack and sample usage in the **Sample Pack Graph** window.
- **History & Appearance**
  - Logs opened projects and extractions to `history.json` with search, `.txt` / `.json` export, and `.json` import.
  - Dark glassmorphic UI with customizable text and accent colors (`appearance.json`).

## Requirements

- Windows (x64 / x86)
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) to run, or the .NET 8 SDK to build from source
- Dependencies: `SharpCompress` (restored automatically via NuGet during build)

## Build from Source

1. Install the .NET 8 SDK on Windows.
2. Clone or download this repository.
3. From the repository folder, run:

   ```powershell
   dotnet build .\FlpExtractor.sln
   ```

4. Run `FlpExtractor.exe` from `bin\Debug\net8.0-windows\` (or build in Release with `dotnet build -c Release .\FlpExtractor.sln`).

The application writes its settings (`appearance.json`, `history.json`, `crash.log`) and output folders (`Extract\`, `Bulk Info\`) next to the executable. Run it from a folder where your Windows account has write permission rather than a protected location such as `Program Files`.

## License

Flpex is distributed under the GNU General Public License, version 3.0 only.
See [LICENSE](./LICENSE) for the complete license text.
Copyright (C) 2026 Flpex contributors.

## طريقة الاستخدام والنصيحة

1. **استخدم نسخة من مشاريعك، وليس ملفاتك الأصلية.** يُنصح بنسخ ملفات المشاريع إلى مجلد منفصل وفحص النسخ.
2. شغّل التطبيق واسحب ملفات `.flp` أو `.zip` أو `.rar` (أو مجلد المشروع) مباشرة إلى النافذة، أو اضغط **Select Project** لاختيار مشروع واحد أو عدة مشاريع/أرشيفات معًا، أو افتح **Bulk Info** لمقارنة عدة مشاريع وتحليل حزم العينات.
3. راجع حالة كل عينة: النقطة الخضراء/الحمراء توضح وجود الملف على القرص، بينما توضح شارات `FLP` و `ZIP` و `RAR` مصدر العينة، ويمكنك نسخ اسم العينة عبر أيقونة النسخ في نهاية كل صف.
4. اضغط **Extract** بجانب أي عينة لنسخها بشكل منفرد، أو اضغط **Extract All** لنسخ جميع العينات المتاحة (بما في ذلك العينات الموجودة داخل ملفات `.zip` و `.rar`). تُحفظ النسخ في مجلد `Extract` بجانب ملف التطبيق دون تعديل أو حذف الملفات الأصلية.
5. استخدم **Bulk Info** و **Sample Pack Graph** لمعرفة العينات ومجلدات الحزم الأكثر استخدامًا.

**تنبيه:** Flpex أداة مستقلة وغير رسمية، ولا تستبدل FL Studio. احتفظ دائمًا بنسخة احتياطية من مشاريعك وملفات الصوت.
