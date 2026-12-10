# Ryzen Temp Glass (v2)

Компактное Windows-приложение на .NET 10 (WinForms + WebView2) для быстрого переключения профилей питания и термолимитов Ryzen (`Ryzen Temp Menu.ps1`).

## Возможности v2

- **4 режима + сброс (`R`)**: `0` Автономный, `1` Тихий (`60°`), `2` Баланс (`75°`), `3` Мощный (`95°`) и возврат прежнего плана.
- **Чистый тёмный минимализм** без лишних визуальных эффектов.
- **Системный трей**: левый или правый клик открывает компактное тёмное меню с выбором режима в 1 клик, переключателем виджета, открытием окна и выходом. Закрытие главного окна (`×` / `Esc`) сворачивает его в трей.
- **Плавающий виджет на рабочий стол**: компактная панель с 4 кнопками, перетаскивается мышкой (позиция и состояние вкл/выкл сохраняются).
- **Настройки** в `%AppData%\RyzenTempGlass\settings.json`: путь к папке `RyzenAdj` (по умолчанию `D:\App\RyzenAdj`), включение и режим «поверх всех окон» для виджета.
- **Надёжность**: таймаут PowerShell 60 сек с принудительным завершением дерева процессов при зависании, проверка наличия скрипта, защита от запуска второго экземпляра.

## Структура

| Файл | Назначение |
|---|---|
| `Program.cs` | Точка входа, UAC, single-instance и `TrayApplicationContext` |
| `AppSettings.cs` | Загрузка/сохранение `%AppData%\RyzenTempGlass\settings.json`, проверка координат |
| `RyzenController.cs` | Движок переключения профилей и чтения текущего плана |
| `GlassWindow.cs` | Главное окно WebView2 и мост с интерфейсом |
| `DesktopWidgetForm.cs` | Плавающий виджет на рабочий стол |
| `TrayManager.cs` | Иконка в трее и тёмное меню |
| `IconHelper.cs` | Загрузка встроенной `CPU.ico` |
| `ui/index.html` | Интерфейс главного окна и настроек |
| `build.bat` | Локальная сборка `win-x64` в `dist\` |
| `.github/workflows/build.yml` | Сборка и unit-тесты на GitHub Actions (`windows-latest`) |

## Сборка на Windows

Запусти `build.bat` или вручную:

```powershell
dotnet publish RyzenTempGlass.csproj -c Release -r win-x64 -p:PublishSingleFile=true --self-contained false -o dist
```

Требуется [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) и WebView2 Runtime. Готовый файл — `dist\Ryzen Temp.exe`.
