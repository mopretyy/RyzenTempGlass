# Проверка v4

## Автоматически
`.github/workflows/build.yml` на Windows:
1. Исторический v2 baseline (это **не v3** и не эталон дизайна).
2. Restore/Release build/xUnit/single-file publish.
3. Запуск самого `dist/Ryzen Temp.exe --capture <isolated-dir>`: реальные WebView-кнопки0–3/R, отдельное окно настроек,6 пресетов/плотность/подпись/масштаб/фиксация/цвета/путь, isolated JSON, screenshot всех поверхностей и стилей.
4. Native present + пиксели реального screen capture, mouse clicks по кругам, drag с сохранением, окно поверх капсулы, Win+D. Съёмка BitBlt(SRCCOPY|CAPTUREBLT); bitmap renderer не подставляется вместо снимка экрана.
5. Копия `Ryzen Temp Preview.exe --preview-check <dir>`: блокировки всех0–3/R на уровне контроллера и отдельные screen PNG меню/настроек/виджета.

Capture использует **только fixture PowerShell**, который пишет JSON. Никакого RyzenAdj или изменения питания.

Дополнительно на Linux worker:
```sh
dotnet build tests/RyzenTempGlass.Tests/RyzenTempGlass.Tests.csproj -c Release -r win-x64
# Это compile check, не выполнение Windows-тестов.
NODE_PATH=/tmp/ui-test/node_modules node scripts/check-ui.cjs
# npm install --prefix /tmp/ui-test playwright && .../playwright install --with-deps chromium
```
Chromium проверяет bridge/layout и настоящее изменение CSS-цвета при смене палитры. Не заменяет Windows/DWM.

## Безопасная визуальная проверка на ПК владельца
**Только `Ryzen Temp Preview.exe`, не переименовывать.** Имя с Preview или флаг `--preview` включает guard до UAC. Манифест asInvoker. Приложение не поднимает права, контроллер не вызывает ps1 и powercfg, использует `%AppData%\RyzenTempGlass\preview-settings.json` вместо обычного JSON. Нормальный exe запрашивает UAC и служит для реальных режимов позже.

1. Скачать Preview из prerelease, запустить без UAC. Если появляется SmartScreen/security warning, **не обходить** — ждать владельца.
2. Снять основное меню; проверить русский текст, отсутствие градусов/dashboard/розовой заливки, видимый статус «Предпросмотр».
3. Кнопкой «Настройки…» открыть отдельное окно, снять. Проверить стили из списка, изменение чёрного/стеклянного/своего цвета, подпись, плотность, фиксацию.
4. Показать desktop, снять капсулу; форма324×60/4 круга/подпись, wallpaper-refraction края. Проверить скрытие/показ из настроек и возврат основного меню. **Не применять режимы**.
5. Закрыть Preview через «Выйти из Ryzen Temp». Не трогать обычное приложение владельца или системные настройки.

Владелец разрешил screen takeover **не раньше23:00UTC (01:00 местного)**10/11 декабря2026. До этого не делать local-device действий.

## Только после отдельного «ок» владельца утром
- Обычный exe/UAC, выбрать папку настоящего RyzenAdj.
- Каждый0–3/R проверить вместе с владельцем: внешний ps1, реальные аппаратные лимиты/план питания и корректность возврата плана.
- Не считать значения в UI доказательством реального Ryzen.
- Отдельно: Win+D/обычное окно/Explorer restart, другой DPI, несколько мониторов и обновление палитры после **его** смены обоев. Не менять обои/питание на его ПК ради ночного теста.

Записывать точную версию/commit, CI run, какие действия реально сделаны, PNG и границы. Не писать «работает на твоём ПК», если есть только CI.
