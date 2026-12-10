# HANDOFF — Ryzen Temp (RyzenTempGlass)

Память проекта для переноса в новый аккаунт Viktor (или любого другого агента). Прочитай целиком — здесь вся история чата, требования, структура файлов, контракт PowerShell-движка и точный план v2.

## Контекст и почему перенос
- Владелец: GitHub `mopretyy`. Пишет по-русски, неформально, на «ты».
- ПК на Windows, проекты в `D:\App\RyzenTempGlass` и `D:\App\RyzenAdj` (папки `RyzenAdj` в репо нет).
- Репозиторий `https://github.com/mopretyy/RyzenTempGlass` уже создан владельцем (публичный, пока пустой — на старом аккаунте Viktor слетел токен GitHub до первого пуша).
- Локально в этом архиве уже лежат исходники v1 + `AGENTS.md` + этот `docs/HANDOFF.md`. Первый шаг на новом аккаунте: залить всё это в `mopretyy/RyzenTempGlass` (`main`), чтобы дальше каждый шаг сразу пушился на GitHub.

## Что было в старом чате (полная сводка)
1. Пользователь прислал исходники `RyzenTempGlass-source.zip` (из `D:\App\RyzenTempGlass`).
2. Мы с ним разобрали стек, выбрали стиль **B — чистый тёмный минимализм (Apple + ChatGPT), без «жидкого стекла»** (если не просит иначе; также приложены макеты A и B).
3. Утвердили план переделки **v2** («делай»), но токен GitHub на этом аккаунте стал невалидным, и владелец перешёл на новый аккаунт с подключённым GitHub.

## Что за файлы есть в проекте (v1)
- `Program.cs` (331 строка) — точка входа WinForms + WebView2:
  - сам поднимает права администратора (при наличии `app.manifest` с `requireAdministrator` это дубль);
  - окно `GlassWindow` (476×396 без рамки, скругление через DWM на Win11 / Region на Win10);
  - встраивает `ui/index.html` через `NavigateToString`;
  - общается с JS через `WebMessageReceived` и `window.__host(...)`: команды `applyProfile`, `dragStart`, `close`, `minimize`;
  - запускает внешний скрипт `D:\App\RyzenAdj\Ryzen Control Classic\Ryzen Temp Menu.ps1`;
  - при запуске определяет активный режим по `D:\App\RyzenAdj\RyzenBattery.state.json` и `D:\App\RyzenAdj\Ryzen Control Classic\Ryzen Last Result.log` + `powercfg /getactivescheme`.
- `ui/index.html` — весь интерфейс v1 (html/css/js, русский язык, сетка 2×2 + кнопка «Вернуть прежний план», горячие клавиши `0–3`, `R`, `Esc`).
- `RyzenTempGlass.csproj` — `.NET 10` (`net10.0-windows`, `win-x64`, `PublishSingleFile=true`, `EnableWindowsTargeting=true`), пакеты `Microsoft.Web.WebView2` (`1.0.3485.44`) и `System.Management` (`10.0.0`, фактически не используется).
- `app.manifest` — `requireAdministrator`.
- `CPU.ico` — иконка приложения (4.2 КБ).
- `README.md`, `.gitignore`.
- `dist/` (была в исходном архиве, не кладём в git) — старая сборка `Ryzen Temp.exe` + `WebView2Loader.dll` + лишние `*.xml` доки.

## Найденные проблемы в v1 (нужно исправить в v2)
1. В `Program.cs` при таймауте `proc.WaitForExit(60_000)` всё равно читается `proc.ExitCode` — при зависании скрипта падает с исключением, а процесс PowerShell остаётся висеть.
2. Жёстко зашиты пути `D:\App\RyzenAdj` и `D:\App\RyzenAdj\Ryzen Control Classic` (должны читаться из настроек, по умолчанию `D:\App\RyzenAdj`).
3. Неиспользуемая зависимость `System.Management`.
4. Нет иконки в трее, нет отдельного компактного виджета на рабочий стол, нет сохранения настроек, дизайн v1 пользователю не нравится.

## Контракт движка (внешний PowerShell-скрипт владельца)
Скрипт лежит у владельца на ПК (не в репо):
`<RyzenAdj>\Ryzen Control Classic\Ryzen Temp Menu.ps1`
- Вызов: `powershell.exe -NoLogo -NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass -File "<script>" -ApplyProfile <0|1|2|3|R> -ResultPath "<tmp.json>"`
- Ответ (JSON в `ResultPath`): `{ "Status": "ACTIVE" | "RESTORED" | "...", "Detail": "...", "BrightnessWarning": bool }`
- Определение текущего профиля при старте:
  - `<RyzenAdj>\RyzenBattery.state.json` -> `BatteryPlan` сравнивается с `powercfg /getactivescheme` -> если совпал, это профиль `0`.
  - иначе `<RyzenAdj>\Ryzen Control Classic\Ryzen Last Result.log` -> последняя строка `Profile key=<1|2|3>; scheme=<GUID>` сравнивается с текущей схемой питания.

## Требования к v2 (утверждённый план)
1. **4 режима (чёткие кнопки, без лишнего мусора):**
   - `0` — Автономный
   - `1` — Тихий
   - `2` — Баланс
   - `3` — Мощный
   (плюс кнопка сброса `R` — «Вернуть прежний план»).
2. **Дизайн:** чистый минимализм в стиле Apple + ChatGPT (тёмная тема, аккуратная типографика, плавные отклики, понятные статусы; можно без громоздкого «жидкого стекла», но по желанию сделать переключатель/аккуратную матовую глубину).
3. **Иконка в системном трее (панель задач):**
   - клик **левой или правой** кнопкой мыши открывает компактное меню/панель с 4 режимами в 1 клик + переключатель «Показать/скрыть виджет» + «Открыть окно» + «Выход» (и показ текущего активного режима).
4. **Виджет на рабочий стол:**
   - компактная плавающая панель с 4 кнопками режимов (нажал — сразу переключил);
   - можно перетаскивать мышкой, позиция сохраняется;
   - в меню трея и в главном окне можно включать/выключать виджет (настройка сохраняется, например в `%AppData%\RyzenTempGlass\settings.json`).
5. **Надёжность и сборка:**
   - убрать баги v1 (таймауты, убийство зависшего процесса, проверка наличия скрипта, настраиваемый путь к `RyzenAdj`, защита от второго экземпляра приложения);
   - настроить `.github/workflows/build.yml` для сборки `win-x64` на GitHub Actions (или удобный `build.bat` для локальной сборки на Windows), так как Linux-агент не может запускать и проверять WinForms/WebView2/RyzenAdj нативно.
6. **Правило по GitHub:** каждый шаг сразу коммитить и пушить в `mopretyy/RyzenTempGlass` (`main`) и обновлять этот `docs/HANDOFF.md`.

## Статус
- Исходники v3 7d9e343 собраны и тесты прошли в Windows CI 48645212551. Добавлен следующий этап: реальный запуск опубликованного exe с Windows GUI capture.

- v3 реализован в исходниках; Windows CI должен проверить сборку. Новые desktop-host и per-pixel alpha, материалы кристалл/матовое/дымчатое, плотность 25–90%, миграция topmost.

- Начат v3: владелец отверг v1/v2. Актуальное направление: `docs/DESIGN.md`, прежний минимализм больше не цель.
- Виджет: только desktop-child над иконками, под приложениями, видим при Win+D; topmost удаляется.
- План: главное окно и режимы → стекло/настройки/desktop-host → Windows smoke и снимки → exe и итоговая передача.
- Предыдущая ошибка WebView2Loader.dll: владелец скопировал только exe из неполного архива. Native loader остаётся встроенным. ПК: Windows 11, .NET Desktop Runtime 10.0.9, запуск с OneDrive/Desktop.

- Реализован v2:
  - новый минималистичный тёмный интерфейс `ui/index.html` (Apple + ChatGPT), 4 режима (`0` Автономный, `1` Тихий, `2` Баланс, `3` Мощный) + сброс `R`, встроенная панель настроек (путь `RyzenAdj`, обзор папки, переключатели виджета);
  - `TrayManager.cs`: иконка в трее с тёмным компактным меню по ЛКМ и ПКМ (режимы в 1 клик, переключатель виджета, открыть окно, выход);
  - `DesktopWidgetForm.cs`: плавающий перетаскиваемый виджет на рабочий стол с 4 кнопками, сохранением позиции и опцией «поверх всех окон»;
  - `GlassWindow.cs` и `Program.cs`: сворачивание в трей при закрытии, защита от второго экземпляра (`Mutex` + `EventWaitHandle`);
  - добавлены unit-тесты `tests/RyzenTempGlass.Tests` и запуск `dotnet test` в GitHub Actions (`windows-latest`).
- Ожидается проверка сборки и тестов в GitHub Actions и живой тест владельцем на Windows.

## Журнал
- **2026-12-10**: Исходники v1 залиты в `mopretyy/RyzenTempGlass` (`main`).
- **2026-12-10**: Добавлены `build.bat` и `.github/workflows/build.yml`, удалён неиспользуемый пакет `System.Management`, обновлён `.gitignore`.
- **2026-12-10**: Добавлены `AppSettings.cs`, `RyzenController.cs` (фикс таймаута и путей) и `IconHelper.cs`.
- **2026-12-10**: Реализованы интерфейс v2 (`ui/index.html`), `GlassWindow`, `TrayManager`, `DesktopWidgetForm`, single-instance в `Program.cs`, обновлены `README.md` и unit-тесты `RyzenTempGlass.Tests`.
- **2026-12-10**: Исключена папка `tests/**` из `RyzenTempGlass.csproj` (`DefaultItemExcludes`), чтобы основной проект не захватывал тестовые `.cs` файлы.
- **2026-12-10**: Добавлен атрибут `DesignerSerializationVisibility.Hidden` на `AllowRealClose` в `GlassWindow` и `DesktopWidgetForm` (фикс `WFO1000` для .NET 10 WinForms).
- **2026-12-10**: Включён `IncludeNativeLibrariesForSelfExtract=true` (чтобы `WebView2Loader.dll` зашивался внутрь одного `Ryzen Temp.exe`) и добавлен `try/catch` при инициализации WebView2.

- **v3 / шаг 1**: `7b2e1f8` записал палитру, поверхности, desktop-only и пределы проверки в `docs/DESIGN.md`. Причина: оба прежних дизайна отвергнуты. Обновление HANDOFF вынесено в следующий коммит из-за ошибки скрипта записи; исправлено сразу.

- **v3 / шаг 2**: Пересобраны главное окно (780×650), навигация, содержательные карточки, состояния и две страницы настроек. Новая палитра jade/ice/iris/apricot применена во всех трёх интерфейсах. Виджет теперь реальный дочерний desktop-host с прозрачным фоном и непрозрачным текстом, без topmost; контекстное меню и трей согласованы. Добавлены миграция настроек и тесты.
- **v3 / исправления надёжности**: обнаружен залипший busy после таймаута (уведомление уходило до finally) — уведомление перенесено после очистки. Ненулевой exitCode PowerShell больше не принимается за успех даже при ACTIVE JSON. Добавлены процессные тесты. Путь теперь подтверждается хостом, ошибки сохранения не скрываются.

- **v3 / шаг 3**: Добавлен изолированный --capture: снимки всех режимов/настроек/трея/виджета и ошибок, реальные клики HTML-контролов и PowerShell-fixture (без RyzenAdj), проверки desktop-child, перекрытия обычным окном и Win+D. Настройки capture хранятся отдельно, не затрагивают пользовательские. CI также снимает исходный v2 b57b316 для сравнения. Артефакты: отдельный exe и Windows-review с PNG/TRX/контрольной суммой.
