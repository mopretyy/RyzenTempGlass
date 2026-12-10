# HANDOFF · Ryzen Temp Glass v3

Это основной файл продолжения с другого аккаунта/ИИ. История v1/v2 и промежуточных диагностик v3 сохранена целиком в `docs/HISTORY.md`. Не восстанавливай требования заново по старым сообщениям.

## Статус
- v3 реализован и запушен в `main`. Код `baccf0f` прошёл полный Windows CI [48649945129](https://github.com/mopretyy/RyzenTempGlass/actions/runs/48649945129): Release build, 16/16 xUnit, single-file publish и настоящий GUI smoke.
- Просмотрены screen PNG, не только логи: стекло действительно прозрачно, режимы/настройки/трей отрисованы, обычное окно перекрывает виджет, Win+D оставляет его на desktop. Pixel assert: 661 светлый пиксель текста, native present error=0. Клики и drag/save проверены реальным mouse input.
- Итоговый выпуск для проверки: `v3.0.0-rc.1`, exe и архив Windows PNG/TRX/SHA256 в [GitHub Releases](https://github.com/mopretyy/RyzenTempGlass/releases/tag/v3.0.0-rc.1). RC означает ожидание живой проверки на ПК владельца, не незавершённую сборку.
- После финального коммита документации CI повторяет весь прогон; exact commit/run/hash итогового exe указаны в release notes и приложенном SHA256.
- **Не проверено:** настоящий скрипт/RyzenAdj и применение лимитов на ПК владельца; его Windows 11/DPI/мониторы/перезапуск Explorer. Следующий шаг — его тест по `docs/TESTING.md`.

## Правила владельца
- GitHub `mopretyy`, русский язык, неформально на «ты», короткий ответ с результатом сначала. Весь UI — по-русски.
- Каждый законченный шаг **сразу коммитить и пушить прямо в `main`**, с причиной изменения и обновлением этого файла. PR не нужен: это явное правило владельца в `AGENTS.md`.
- Не писать «работает» про настоящий Ryzen/Windows владельца без его живого подтверждения. Разделять CI, fixture и реальный компьютер.
- Бинарники/скриншоты не коммитить. Exe — в GitHub Releases; PNG/TRX — в Actions artifacts и архиве проверки.

## Актуальные требования v3
Владелец отверг оба предыдущих оформления: и v1 с тёмными стеклянными карточками, и плоский минимализм v2. Просит полностью новый вид всех поверхностей, более содержательные режимы и приятные цвета.

Виджет: полупрозрачное стекло с настройкой внешнего вида; **только слой рабочего стола** — поверх обоев/иконок, ниже любого окна приложения, виден после Win+D. Не topmost и не обычное bottommost-окно.

ПК владельца: Windows 11, .NET Desktop Runtime 10.0.9, запуск exe из `C:\Users\mopre\OneDrive\Desktop\`. Обои — тёмно-синие с фиолетовыми топографическими линиями. Скриншоты CI используют похожие синтетические обои, не копию его рабочего стола.

Предыдущий сбой WebView2Loader.dll был ошибкой распаковки владельца: он перенёс только один файл из старого архива. Начиная с b57b316 native loader встроен в single-file exe; v3 сохраняет это.

## Реализовано
- Новый dashboard 780×650: боковая навигация, текущий профиль, четыре карточки с пиктограммами, назначением и лимитом, сброс прежнего плана. Заданные °C честно отделены от реальной температуры (датчиков в приложении нет).
- Новая палитра: нефрит #66DDB5, лёд #80CAFF, ирис #B9ABFF, абрикос #FFBD85 на графите #101723. Точные решения — `docs/DESIGN.md`.
- Две страницы настроек: внешний вид виджета и подключение RyzenAdj. Материалы «Кристалл»/«Матовое»/«Дымчатое», плотность 25–90%, живой предпросмотр. Это попиксельная прозрачность с оттенком и бликом, **не системное размытие фона**.
- Виджет 432×112: непрозрачный текст над прозрачным фоном, четыре кнопки с лимитами, активный режим, перетаскивание за заголовок, сохранение позиции, контекстное меню. Обычное окно всегда выше него.
- `DesktopHost` находит `SHELLDLL_DefView`; виджет — его настоящий child. Никакого top-level fallback: без Explorer скрывается и повторяет подключение. Старый `WidgetTopMost` игнорируется и исчезает после сохранения.
- Новый трей/контекстные меню и multi-resolution иконка чипа с молнией. Иконка воспроизводится `uv run --with pillow python scripts/make-icon.py`.
- Исправлены два дефекта движка: final notification после таймаута теперь приходит с `IsBusy=false`; ненулевой exitCode не становится успехом даже при JSON `ACTIVE`.
- SDK закреплён в `global.json` на .NET 10; версия 3.0.0. Framework-dependent exe требует Desktop Runtime 10 x64 и WebView2 Runtime. Runtime minimum 10.0.0, patch roll-forward позволяет запуск на 10.0.9.

## Проверка и ограничения
См. `docs/TESTING.md` и приложенные к выпуску/Actions PNG, `smoke-checks.txt`, `tests.trx`, SHA256.

- Windows CI собирает Release, запускает **16 xUnit**, публикует single-file exe и запускает именно опубликованный файл.
- GUI smoke нажимает настоящие HTML-контролы WebView2, вызывает безопасный fixture PowerShell, проверяет 0–3/R, материалы, плотность, сохранение, скрытие/показ, ошибочный/правильный путь.
- Проверки desktop: child-parent, native UpdateLayeredWindow, реальные пиксели текста, настоящие клики мыши по кнопкам виджета, drag/save, перекрытие обычным окном, Win+D.
- `--capture <папка>` использует отдельный fixture-settings.json и тестовый скрипт; **не использует настройки владельца и не меняет Ryzen/питание**.
- Для снимков layered windows используется native `BitBlt(SRCCOPY | CAPTUREBLT)`. Без CAPTUREBLT GDI может снять только обои, хотя окно видно/кликабельно. `Graphics.CopyFromScreen` .NET 10 отвергает комбинацию enum — не возвращать этот вариант. Исходный diagnostic bitmap не выдавать за screen capture.
- CI `windows-latest` фактически Windows Server 2025 build 26100 с интерактивной оболочкой, 1024×768, масштаб 100%. Это не Windows 11 владельца. Несколько мониторов, иной DPI, перезапуск Explorer и настоящий RyzenAdj требуют его живой проверки.

## Контракт настоящего движка (не менять без владельца)
На компьютере владельца, **не в репозитории**:
`<RyzenAdj>\Ryzen Control Classic\Ryzen Temp Menu.ps1`

```text
powershell.exe -NoLogo -NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass
 -File "<script>" -ApplyProfile <0|1|2|3|R> -ResultPath "<tmp.json>"
```

Ответ UTF-8 JSON:
`{"Status":"ACTIVE"|"RESTORED"|"...","Detail":"...","BrightnessWarning":false}`

Режимы: `0` Автономный, `1` Тихий 60°, `2` Баланс 75°, `3` Мощный 95°, `R` вернуть прежний план. Цифры — договорённость с внешним скриптом, приложение их не перепрошивает.

Определение активного режима при обычном запуске:
1. `powercfg /getactivescheme`.
2. `<RyzenAdj>\RyzenBattery.state.json` → `BatteryPlan` совпадает с текущим GUID → профиль 0.
3. Иначе последняя совпадающая запись `Profile key=<1|2|3>; scheme=<GUID>` в `<RyzenAdj>\Ryzen Control Classic\Ryzen Last Result.log`.

По умолчанию `D:\App\RyzenAdj`; можно выбрать корень или саму папку `Ryzen Control Classic`.
Таймаут 60 секунд, дерево зависшего PowerShell принудительно завершается.

## Карта файлов
| Файл | Назначение |
|---|---|
| `Program.cs` | UAC, один экземпляр, контекст трея, обычный/capture запуск |
| `GlassWindow.cs`, `ui/index.html` | WebView2, мост команд, dashboard и настройки |
| `RyzenController.cs` | PowerShell, результаты, текущий профиль, события |
| `AppSettings.cs` | JSON, миграция/валидация внешнего вида, пути и координаты |
| `DesktopHost.cs`, `DesktopWidgetForm.cs` | Shell child, per-pixel glass, ввод/drag и восстановление |
| `TrayManager.cs`, `IconHelper.cs` | Трей, меню и встроенная иконка |
| `WindowsCapture.cs` | Изолированный Windows GUI smoke и screen capture |
| `.github/workflows/build.yml` | Windows build/test/publish/capture/artifacts |
| `scripts/Capture-Baseline.ps1` | Реальная Windows-съёмка неизменённого v2 b57b316 |
| `scripts/Prepare-Desktop.ps1` | Синтетические обои только для CI |
| `tests/RyzenTempGlass.Tests/` | 16 unit/process проверок |

Настройки: `%AppData%\RyzenTempGlass\settings.json`, WebView2 cache: `%TEMP%\RyzenTempGlass_WebView2`.
Сборка: `build.bat` на Windows с .NET 10 SDK. Linux-агент не запускает WinForms/RyzenAdj.

## Журнал v3 (причины и последовательность)
- `7b2e1f8`, `0d9996a`: записаны новый дизайн и desktop-only вместо отвергнутого минимализма; ошибка скрипта записи HANDOFF исправлена отдельным немедленным коммитом.
- `7d9e343`: новый dashboard, все настройки/меню, glass widget, desktop-host, миграция topmost, регрессионные тесты и два исправления PowerShell.
- `ac1f79f`: добавлены реальный Windows запуск exe, baseline v2, снимки и GUI smoke, отдельное хранилище capture-настроек.
- `17d9d0b`, `7e879f4`: по первым Windows PNG уплотнены настройки, обновлена иконка, добавлены README/TESTING; исправлен borderless sizing; дополнение журнала после ошибки экранирования скрипта.
- `f8eee39`: smoke дополнен настоящими mouse clicks/drag/save; число тестов уточнено по TRX: 16.
- `84f6075`, `d5018b0`: визуальные assertions не заменяются HWND/hit tests; добавлены native diagnostics/pixel assert, исправлен WFO1000 диагностического свойства, закреплён SDK 10 и minimum runtime.
- `f5a4f27`: виджет перенесён внутрь icon-surface `SHELLDLL_DefView`; sibling-parent рассматривался как гипотеза пропавшего screen capture. Не считать её доказанным корнем.
- `208decd`: найден конкретный дефект screenshot-стенда — отсутствовал CAPTUREBLT для WS_EX_LAYERED. Включён полный реальный screen capture; source bitmap не подставляется в снимки.
- `baccf0f`: .NET 10 отвергает комбинированный enum в Graphics.CopyFromScreen; захват переведён на native BitBlt(SRCCOPY|CAPTUREBLT) с освобождением DC. Полный Windows CI 48649945129 зелёный, видимые стеклянные PNG просмотрены.
- Финальная передача: вместо противоречивых накопленных статусов этот файл структурирован заново; исходный HANDOFF целиком сохранён в HISTORY. Причина — другой аккаунт/ИИ должен продолжить только по репозиторию. Код после зелёного baccf0f не менялся, финальный CI повторяет проверки на документационном commit.

Дальше — только живой тест владельца по чек-листу `docs/TESTING.md`; любые новые изменения так же записывать с причиной, коммитом и проверкой.
