# Референсы и токены дизайна v7 — основное меню Ryzen Control

- **Дата:** 31.12.2026 (Europe/Chisinau)
- **Статус:** исследование завершено; токены внедрены в `ui/index.html` (v7, раздел «Реализовано в ui/index.html»); живой WebView2 не проверялся (headless Chromium, сборка и тесты).
- **Задача:** новое тёмное основное меню Ryzen Control (WebView2, 380×~760 логических px) в духе «рабочий инструмент»: ChatGPT desktop + hoplite.sh + Capy + нативный WPF/WinUI Fluent (Windows 11).
- **Граница:** старый glassmorphism / wallpaper-glass (v6 и раньше) референсом не является и не рассматривался. Текущий `ui/index.html` не открывался.
- **Область изменений:** создан только этот файл (`docs/design-v7/REFS.md`). `ui/index.html`, `scripts/check-ui.cjs`, `GlassWindow.cs`, `docs/HANDOFF.md` не трогались; коммитов нет.

## Как проверялись источники

- Каждый URL ниже открыт через `web_fetch` **31.12.2026**; статус и то, что именно подтверждено, — в разделах и в сводной таблице в конце.
- Один URL не открылся: `https://raw.githubusercontent.com/aristocratos/btop/main/themes/Default.theme` (404 — встроенная тема btop не лежит файлом); в таблицу референсов он не включён.
- Изображения и скриншоты **не открывались** (ограничение задачи: только web_search / web_fetch / чтение и запись одного файла). Поэтому все выводы — это текстовая выжимка из самих страниц и опубликованных на них замеров CSS/кистей, а не визуальный разбор картинок. Где страница даёт только каталог экранов без токенов (Crossframe) или только маркетинговую палитру (BrandFast), это сказано прямо.
- Контрасты токенов в разделе «Токены v7» посчитаны по формуле WCAG 2.x (relative luminance) для пар «текст на поверхности»; значения округлены до 0,1.

---

## Таблица референсов

| № | Референс | Тип | URL | Что берём одной строкой |
|---|----------|-----|-----|--------------------------|
| 1 | Hoplite (сайт, бренд, обзоры) | Dev-tool / рабочая станция для агентов; тёмный продукт в мокапах | https://hoplite.sh · https://hoplite.sh/branding · https://designmunk.com/hoplite/ | Три цвета, редкий акцент («One thing per view»), hairline вместо теней, радиус 12px, плотные строки-статусы. |
| 2 | ChatGPT desktop/web, тёмная тема | AI-ассистент, десктоп + веб | https://opendesignmd.com/designs/chatgpt/ · https://getappdesign.md/designs/chatgpt · https://www.uiskillbook.com/design-md/openai.md | Ступенчатые серые поверхности `#171717→#212121→#2f2f2f→#414141`, монохром + цвет только как статус, строки 36px/radius 10, hairline-границы. |
| 3 | Capy (changelog + docs UI plugins) | AI-платформа для инженерных команд | https://capy.ai/changelog/0.13.0 · https://capy.ai/changelog/0.6.0 · https://docs.capy.ai/plugins/ui | Один дефолтный акцент (Capy blue), «утопленные» поля, всплывающие скруглённые листы, единый стиль rows/tables/sheets, примитивы Card/Stat/Sparkline/Empty. |
| 4 | Microsoft Fluent 2 / WinUI 3 (Learn) | Официальная система Windows 11 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry · …/typography · …/color · …/layering · https://fluent2.microsoft.design/shapes | Радиусы 8/4, Segoe UI Variable + тип-рамп, акцент только на интерактив, elevation = 1px контур, сетка 8/12/16. |
| 5 | WPF Fluent (WPF UI + .NET 9 ThemeMode) | Реализация Fluent в WPF + замер кистей | https://github.com/lepoco/wpfui · https://s-iguchi09.github.io/articles/wpf-fluent-design-with-systemcolors/ | Замеренные тёмные кисти Fluent: фон `#202020`, карточка `#0DFFFFFF` (5% белого), текст `#FFFFFF`/`#C5FFFFFF`; `ThemeMode`, `Card`, `FluentWindow`. |
| 6 | Windows 11 Task Manager (тёмная, WinUI) | Системный монитор | https://www.windowscentral.com/whats-new-task-manager-windows-11-version-22h2 · https://pureinfotech.com/windows-11-new-task-manager-dark-mode/ | Hero-строка с 3–5 ключевыми метриками сверху, левая навигация, акцент только на данные (heatmap), скругления и новая иконография. |
| 7 | Stats (exelban) | Системный монитор macOS | https://github.com/exelban/stats · https://mac-stats.com/ | Один модуль = одна карточка; виджет = число / график / шкала / точка; компактные значения + список топ-процессов. |
| 8 | btop++ | TUI-монитор ресурсов | https://github.com/aristocratos/btop · https://raw.githubusercontent.com/aristocratos/btop/main/themes/flexoki-dark.theme · https://raw.githubusercontent.com/aristocratos/btop/main/themes/tokyo-night.theme | Боксы с заголовком и разделителем, `meter_bg` отдельно от заливки, `selected_bg`, `inactive_fg`, `graph_text`; графы — без радужных градиентов. |

---

## 1. Hoplite

- **URL:** https://hoplite.sh · https://hoplite.sh/branding · https://designmunk.com/hoplite/ · https://www.saasframe.io/examples/hoplite-landing-page · https://bestsaas.design/inspiration/hoplite
- **Тип:** сайт дев-инструмента для запуска команд кодинг-агентов + бренд-страница + сторонние разборы дизайна.
- **Проверка (31.12.2026):** все 5 страниц открылись. Бренд-страница подтверждает три цвета и два шрифта; DesignMunk публикует замеры CSS (радиусы, отступы, тени, цвета); hoplite.sh — лендинг со встроенными мокапами продукта (тёмные панели: список тредов, лог агента, PR-панель). Скриншоты не открывались — выводы по тексту страниц и опубликованным замерам.
- **Приёмы:**
  - **Поверхности/цвета:** три цвета на бренд — Ink `#121212`, Ember `#FF3616`, Ground `#EAEAEA`; тёмные панели продукта почти чёрные, глубина — тоном и 1px-границами; тень только измеренная малая `rgba(0,0,0,.04) 0 1px 2px`.
  - **Акценты:** «Ember is the accent, so keep it rare. One thing per view» — один акцент на один смысл в экране; на тёмной панели «Secure by default» «faint orange line … the only colour in the block».
  - **Типографика и числа:** Funnel Display (заголовки/вордмарк) + Funnel Sans (текст/интерфейс); вес 400 на всех уровнях, иерархия — размером и отступами; плотные метаданные вида «4m», «3h», «12m», «Worked for 1m 52s», «3 tool calls», «Checks 10/10», «+84 −23», нумерованные шаги 01…24.
  - **Карточки/сетка/плотность:** единый радиус 12px на кнопках, карточках, модалках; отступы 6/16/28/48/96 (компактно внутри, просторно между); плотные строки-списки со статусами («In progress 2», «Archived») и компактными бейджами.
  - **Состояния/фокус:** статусы — текст + маленькая метка («Waiting on your review», «16 of 24 agents done», «Checks 10/10»), не цветная заливка; «None yet», «No open comments» — честные пустые значения.
  - **Иконки:** в мокапах — мелкие линейные иконки; логотип-марка отдельно от вордмарка.
  - **Чего не берём:** маркетинговые градиентные блики по краям, оранжево-синюю полосу в футере и светлый фон лендинга.

## 2. ChatGPT desktop/web, тёмная тема

- **URL:** https://opendesignmd.com/designs/chatgpt/ · https://getappdesign.md/designs/chatgpt · https://www.uiskillbook.com/design-md/openai.md · https://help.openai.com/en/articles/11958281-updating-your-visual-experience-on-chatgpt · https://hermesagent.com/marketplace/chatgpt-style · https://crossframe.co/mac/chatgpt · https://github.com/nisavid/chatgpt-linux/blob/main/DESIGN.md
- **Тип:** AI-ассистент, тёмная тема десктоп/веб; независимые замеры и сводки.
- **Проверка (31.12.2026):** все страницы открылись. OpenDesignMD и getappdesign дают таблицы токенов и замеры (помечены `[Measured]`); uiskillbook — сводка по бренду OpenAI; help.openai.com — официальная справка по Appearance/Contrast/Accent; Hermes — неофициальная тема, повторяющая оболочку; Crossframe — только каталог 76 экранов Mac-приложения без токенов (цветов оттуда не брали); nisavid DESIGN.md — наблюдения по Linux-форку (спейсинг 4/8/16, моно 11px).
- **Приёмы:**
  - **Поверхности/цвета:** ступени `#000` (canvas) → `#181818` (rail) → `#212121` (surface) → `#2F2F2F` (surface-quiet) → `#303030` (elevated), границы `#414141`; тёмные карточки плоские, с тонкими границами и мелкими тональными сдвигами; тени минимальны.
  - **Типографика и числа:** системный шрифт; body 16/24, label 14/20, fine print 12/16; строка сайдбара 14/20 (tracking −0.15); composer 17/24; заголовок промпта 24/28; иерархия «весом и размером, но без крупных скачков»; крупные 1.5–1.875rem — редко, только для заголовков страниц.
  - **Карточки/сетка/плотность:** узкий рельс + центральная колонка; строки сайдбара 36px высотой, радиус 10; кнопки-пилюли 44px; composer — скруглённая карточка с hairline-границей; много пустого места вокруг главной задачи.
  - **Состояния/фокус:** активный пункт — скруглённая подсветка строки; метаданные показываются на hover (в Hermes: «no idle dots or age stamps — they show on hover»); running-сессия — пульсирующая строка и кольцо; звёздочка избранного — только на hover.
  - **Акценты:** цвет = статус. Синий `#66B5FF` — только крошечные активные маркеры; зелёный `#66D492` — позитивные маркеры; белый — главный цвет действия в тёмной теме; синий — дефолтный акцент по справке OpenAI (нейтральный Black/White — опция); монохром — норма.
  - **Иконки:** линейные иконки в рельсе, «иконка ведёт, текст поддерживает»; без декоративных бейджей.
  - **Чего не берём:** полноэкранный `#000` (нам нужен `#171717`, чтобы не было гало и чтобы карточки читались), белые «листы-документы» посреди тёмного шелла, пилюли на всё.

## 3. Capy (changelog + docs UI plugins)

- **URL:** https://capy.ai/changelog/0.13.0 · https://capy.ai/changelog/0.6.0 · https://docs.capy.ai/plugins/ui · https://brandfast.dev/brands/capy.ai · https://capy.ai
- **Тип:** AI-платформа для инженерных команд (веб/десктоп); дизайн-система описана через changelog и docs.
- **Проверка (31.12.2026):** все страницы открылись. Changelog 0.13.0 (18.12.2026) — «Refreshed design system»; 0.6.0 (27.10.2026) — «default accent is Capy blue»; docs UI plugins — перечень примитивов и тонов; BrandFast — маркетинговая палитра (`#63C8C1`/`#339997`/`#267B7A`, Inter, base 8px), это бренд, а не токены тёмного приложения. Публичных hex тёмной темы Capy в источниках нет — отмечено как пробел.
- **Приёмы:**
  - **Поверхности/цвета:** единый визуальный стиль полей, строк, таблиц, листов и диалогов; «Fields sit in a recessed well» — поле утоплено (темнее карточки); «sheets … float with rounded corners» — всплывающие листы скруглены.
  - **Акценты:** один дефолтный акцент на всё приложение (Capy blue), переносится в бейджи, темы кода, артефакты; тема = цвета + фон + эффект (фоновый эффект/блюр осознанно не берём).
  - **Типографика и числа:** UI-примитивы `Text`/`Heading`/`Code`/`Badge`/`Stat`/`Table`/`Sparkline` — числа и статы как первоклассные компоненты; тона текста `default`/`muted`.
  - **Карточки/сетка/плотность:** `Stack` с gap 8 и 12 в примерах документации; `Card`/`Divider`/`Grid`; компактные `Row`/`List`/`Table`; на узком окне строка «имя + роль + способ входа под именем», чтобы меню строки не уезжало за скролл (адаптивность под 380px).
  - **Состояния/фокус:** тона строго семантические — `neutral`, `accent`, `success`, `warning`, `danger`; `Text` — `default`/`muted`; `Empty` и `Loading` — штатные компоненты (честные пустые состояния).
  - **Иконки:** встроенный набор иконок, слоты с иконкой и заголовком; без эмодзи.
  - **Чего не берём:** «dashboard background brightness, blur, opacity, fade» и фоновые эффекты — это тот самый glass-подход, от которого уходим.

## 4. Microsoft Fluent 2 / WinUI 3 (Microsoft Learn, Fluent 2)

- **URL:** https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry · …/typography · …/color · …/layering · https://learn.microsoft.com/en-us/windows/apps/design/style/spacing · https://learn.microsoft.com/en-us/windows/apps/develop/platform/xaml/xaml-theme-resources · https://learn.microsoft.com/en-us/windows/apps/develop/ui/theming · https://fluent2.microsoft.design/shapes
- **Тип:** официальная дизайн-система Windows 11 / WinUI 3.
- **Проверка (31.12.2026):** все страницы Learn и Fluent 2 открылись. `xaml-theme-resources` отдал контент, хотя сверху показывает служебное уведомление об авторизации; значения тёмных кистей взяты из замера s-iguchi09 (см. №5).
- **Приёмы:**
  - **Поверхности/цвета:** тёмные цвета = фоновые поверхности меньшей важности, важные — светлее и ярче; два слоя: base (навигация/команды) и content (карточки); глубина — 1px контур + малая тень (elevation: layer 1, control 2, card 8, tooltip 16, flyout 32, dialog 128; pressed опускается с 2 до 1).
  - **Радиусы:** 8px — верхнеуровневые контейнеры (окна, флайауты, диалоги), 4px — внутристраничные контролы (Button, ListView, TextBox), 0 — прямые стыки; Fluent 2: 0/2/4/8/12 + circle; не скруглять у края экрана и между соприкасающимися элементами.
  - **Типографика и числа:** Segoe UI Variable, оси wght 100–700 и opsz 8–36pt (opsz подключается автоматически); Regular для текста, Semibold для заголовков (Bold не в рампе); тип-рамп 12/16, 14/20, 18/24, 20/28, 28/36, 40/52, 68/92; минимум 12px Regular / 14px Semibold; sentence case; строки 50–60 символов.
  - **Карточки/сетка/плотность:** 8px между кнопками и до флайаута, 8px контрол↔заголовок, 12px контрол↔подпись и между контент-областями, 16px поверхность↔край текста; списки — Body + Caption + иконки 32px; Body Strong для заголовков секций.
  - **Состояния/фокус:** hover/pressed меняют высоту тона и контур; акцент — только для интерактивности и состояния; «выберите один цвет для интерактивных элементов».
  - **Акценты:** системный акцент Windows по умолчанию — синий (`#0078D4`; в тёмной теме WinUI `AccentFillColorDefault` = `SystemAccentColorLight2` ≈ `#60CDFF`, текст на акценте — чёрный); акцент используется скупо; цвет не должен быть единственным различителем (красно-зелёный дальтонизм ~8% мужчин).
  - **Иконки:** Fluent-иконки, тонкие штрихи; stroke-токены 1/2/3/4px, round caps (Fluent 2 Shapes).

## 5. WPF Fluent (WPF UI + .NET 9 ThemeMode)

- **URL:** https://github.com/lepoco/wpfui · https://s-iguchi09.github.io/articles/wpf-fluent-design-with-systemcolors/
- **Тип:** библиотека Fluent для WPF + практический замер Fluent-кистей в .NET 10 / Windows 11.
- **Проверка (31.12.2026):** обе страницы открылись. WPF UI — README (`FluentWindow`, `Card`, `Navigation`, темы; без токенов). s-iguchi09 — замеренные значения кистей при `ThemeMode=Dark` и `ThemeMode=Light`.
- **Приёмы:**
  - **Поверхности/цвета (замер, Dark):** `ApplicationBackgroundBrush` `#FF202020`; `CardBackgroundFillColorDefaultBrush` `#0DFFFFFF` (белый ~5% — карточка как полупрозрачный слой поверх фона); `TextFillColorPrimaryBrush` `#FFFFFFFF`; `TextFillColorSecondaryBrush` `#C5FFFFFF` (~77% белого). В Light: фон `#FAFAFA`, карточка `#B3FFFFFF`, текст `#E4000000`.
  - **Типографика:** наследуется от Fluent (Segoe UI Variable); роли разделены: page background / card surface / accent.
  - **Карточки/сетка/плотность:** `Card` как базовая единица, `FluentWindow` с навигацией; «иерархия через контраст фона и границы, а не тени».
  - **Состояния/фокус:** hover/press задаются шаблоном контрола; `DynamicResource` для переключения тем.
  - **Акценты:** `AccentFillColorDefaultBrush` в замере `#FFF38064` — это личный акцент пользователя Windows (красный), т.е. акцент не хардкодить, а держать одним токеном.
  - **Вывод для нас:** карточка = `rgba(255,255,255,.05–.08)` поверх `#202020` или сплошной `#1f1f1f`/`#262626` — ступень одинаковая; берём сплошные hex (стабильнее в WebView2).

## 6. Windows 11 Task Manager (тёмная, WinUI)

- **URL:** https://www.windowscentral.com/whats-new-task-manager-windows-11-version-22h2 · https://pureinfotech.com/windows-11-new-task-manager-dark-mode/ · https://www.bleepingcomputer.com/news/microsoft/hands-on-with-windows-11s-new-task-manager/
- **Тип:** системный монитор Windows 11 — референс «рабочего инструмента» №1.
- **Проверка (31.12.2026):** все три открылись. Pureinfotech (январь 2022, ранний билд), Windows Central (сентябрь 2022, релиз 22H2) и BleepingComputer (сентябрь 2022) описывают один и тот же редизайн: Fluent UI/WinUI, левая навигация, hero-блок сверху, тёмная тема, скругления, heatmap в акцентном цвете.
- **Приёмы:**
  - **Поверхности/цвета:** тёмная и светлая темы из системы; mica-подложка (нам не нужна — запрещена), скруглённые углы, обновлённая иконография.
  - **Типографика и числа:** hero-блок сверху с именем устройства и ключевыми числами (CPU, RAM; в раннем билде — CPU/GPU/память/диск/сеть), ниже — плотная таблица процессов; heatmap-числа в акцентном цвете.
  - **Карточки/сетка/плотность:** левая панель навигации (гамбургер), контент одной колонкой; компактные строки процессов с иконками без фоновых плашек.
  - **Состояния/фокус:** heatmap меняет насыщенность по величине; если акцент пользователя делает информацию нечитаемой — показывается дефолтный синий (акцент подчинён читаемости данных).
  - **Акценты:** акцент только на данных (heatmap), не на хроме; дефолт — синий.
  - **Иконки:** новая системная иконография, иконки приложений без плашек.
  - **Чего не берём:** mica/прозрачность окна.

## 7. Stats (exelban)

- **URL:** https://github.com/exelban/stats · https://mac-stats.com/
- **Тип:** открытый системный монитор macOS (menu bar).
- **Проверка (31.12.2026):** обе открылись. mac-stats.com содержит описания модулей и ссылки на тёмные скриншоты (`Stats-dark-1280.webp`, `modules-dark/cpu.webp`); сами картинки не открывались — выводы по тексту.
- **Приёмы:**
  - **Поверхности/цвета:** нативные тёмные панели macOS; каждый модуль (CPU, GPU, RAM, Disk, Sensors, Network, Battery, Bluetooth, Clock) — отдельная карточка со своим набором виджетов.
  - **Типографика и числа:** «Every module can be shown as a chart, a number, a gauge or a dot» — одно число крупно, остальное мелко; компактные значения в menu bar; рядом — список самых прожорливых процессов.
  - **Карточки/сетка/плотность:** модульность — одна метрика = один блок; 13 типов виджетов (Mini, Line chart, Bar chart, Pie chart, Network chart, Speed, Label, Tachometer, Memory, Battery, Stack, Dot, Text).
  - **Состояния/фокус:** виджеты переставляются и перекрашиваются пользователем — выбор пользователя часть состояния.
  - **Акценты:** цвет на модуль у пользователя, по умолчанию сдержанно; для нас — один акцент на все графики.
  - **Чего не берём:** тахометры, пироги и разноцветные виджеты — визуальный шум.

## 8. btop++

- **URL:** https://github.com/aristocratos/btop · https://github.com/aristocratos/btop/tree/main/themes · https://raw.githubusercontent.com/aristocratos/btop/main/themes/flexoki-dark.theme · https://raw.githubusercontent.com/aristocratos/btop/main/themes/tokyo-night.theme
- **Тип:** TUI-монитор ресурсов (плотность, числа, графики).
- **Проверка (31.12.2026):** все перечисленные открылись; `…/themes/Default.theme` по прямому URL вернул 404 (встроенная тема, файла нет) — отмечено, не использовано. Разобраны темы flexoki-dark и tokyo-night.
- **Приёмы:**
  - **Поверхности/цвета:** `main_bg` (`#100F0F` flexoki, `#1a1b26` tokyo), `main_fg` (`#CECDC3` / `#cfc9c2`), `title` (`#FFFCF0` — ярче основного текста), `div_line` и рамки боксов (`#403E3C` / `#565f89` — приглушённые).
  - **Типографика и числа:** `graph_text` (`#878580`) — подписи поверх графиков, приглушённые; моно-цифры по определению TUI; заголовок бокса — единственный яркий текст.
  - **Карточки/сетка/плотность:** боксы с заголовком и разделителем; внутри — meter (`meter_bg` `#343331` — трек, отдельный цвет заливки) и график; процессы — плотная таблица с выделенной строкой.
  - **Состояния/фокус:** `selected_bg` (`#403E3C` / `#414868`) + `selected_fg`; `inactive_fg` (`#575653` / `#565f89`) для отключённого; `hi_fg` (`#DA702C` / `#7dcfff`) — только для горячих клавиш/акцента.
  - **Акценты:** в btop графы и meter могут быть градиентами start/mid/end (зелёный→жёлтый→красный) — это тот самый «светофор», который мы не берём; берём структуру: трек отдельно от заливки, один цвет на смысл, порог — отдельной тонкой меткой.
  - **Чего не берём:** многоцветные градиенты графиков, разные цвета рамок боксов (`cpu_box`/`mem_box`/`net_box`/`proc_box`).

---

## Выжимка приёмов для v7

1. **Сплошные тёмные поверхности, без блюра и градиентов.** Четыре ступени: `#171717` (окно) → `#1f1f1f` (карточка) → `#262626` (вложенная карточка / hover) → `#2f2f2f` (активный сегмент / чип). Глубина — тоном и hairline, не тенью (ChatGPT, Fluent layering, Hoplite).
2. **Один hairline 1px `rgba(255,255,255,.08)`** на границах карточек и разделителях строк; `rgba(255,255,255,.14)` — только на hover-обводке и контролах. Контур 1px — как stroke width 1 в Fluent elevation.
3. **Радиусы:** окно 8, hero 16, карточки 14/12, внутренние 10/8, pill 999. Не больше трёх радиусов в одном блоке; вложенный радиус = внешний − 4; у края окна не скруглять.
4. **Один акцент — синий `#6ea8fe`**, только на интерактивном и состоянии: фокус, активный таб, выбранная строка, primary-кнопка, линия графика. Акцентная заливка — только `--accent-soft` (14%); акцент ≤ ~5% пикселей экрана.
5. **Цвет = статус.** `--ok`/`--warn`/`--danger` — только точка 6px, тонкий текст или бейдж; никогда не фон карточки и не градиент графика; статус всегда дублируется иконкой/подписью (дальтонизм ~8% мужчин, Microsoft Learn Color).
6. **Числа — табличные.** `font-variant-numeric: tabular-nums lining-nums`; единицы измерения — mono 11px `--text-3`; главное число — 44/44 Display 600; цифры не «прыгают» при обновлении (фиксированная ширина разрядов).
7. **Иерархия заголовков:** 22/28 (окно) → 18/24 (секция) → 15/20 (карточка) → 13/18 (строка); вес 600, sentence case; caps 10px — только для кикера секции, не для предложений.
8. **Сетка 4/8:** отступы 4/8/12/16/20/24/32; padding карточки 16, hero 20–24; gap между карточками 12; высота строк 36–40 (плотная 32), контролов 32; цель нажатия ≥ 32×32.
9. **Иконки — stroke 1.5–1.6px**, 16/18/20px, round caps/joins, `currentColor`, без эмодзи и заливок; статус-точка 6px; в навигации иконка всегда с подписью.
10. **Состояния:** hover — шаг поверхности вверх (`--card → --card-2`), active — обратно вниз без `scale`; selected — `--accent-soft` + 2px акцентная планка слева; `:focus-visible` — кольцо 2px `--accent-line`; disabled — `--text-3` + 50% opacity, без hover.
11. **Переходы 120–180ms**, `cubic-bezier(.2,0,0,1)`, только цвет/фон/граница/opacity; `prefers-reduced-motion: reduce` → 0ms; без bounce/spring/parallax.
12. **Плотность «рабочего инструмента»:** одна карточка = одна метрика/один смысл; hero-строка с 3–5 ключевыми числами сверху (Task Manager), ниже — плотные строки 36–40px с hairline-разделителями; без «воздуха» маркетингового лендинга.
13. **Честные пустые состояния и ошибки:** «Нет данных» + причина + одна кнопка действия; нулевая линия вместо выдуманного графика; прочерк вместо нуля; никаких shimmer-скелетонов — только сплошной placeholder.
14. **Текст:** Segoe UI Variable Text/Display (opsz включается сам), моно Cascadia Mono/Consolas — только числа, единицы, ID; минимум 12px для связного текста, 10–11px — только мета и единицы; контраст текста ≥ 4.5:1 (`--text-3 #909090` — нижняя граница).

---

## Токены v7 (проектные)

> Значения проектные (сняты не с текущего `ui/index.html` — по условию старый дизайн не смотрим). Контрасты посчитаны по WCAG 2.x для указанных пар; после внедрения проверить на реальном мониторе в WebView2.

### Поверхности и границы

| Переменная | Значение | Роль и обоснование |
|---|---|---|
| `--bg` | `#171717` | Фон окна. Как тёмный canvas/rail у ChatGPT (`#171717`/`#181818`); не `#000`, чтобы не было гало и читались карточки. |
| `--well` | `#121212` | Утопленное поле ввода, трек прогресса, «шов» между секциями. Capy 0.13: «fields sit in a recessed well»; ChatGPT rail `#181818` темнее canvas. |
| `--card` | `#1f1f1f` | Базовая карточка/секция. Ступень +8 к фону (как `#171717→#212121` у ChatGPT и `#202020` у Fluent dark). |
| `--card-2` | `#262626` | Вложенная карточка, hover строки/карточки, заголовок таблицы. |
| `--card-3` | `#2f2f2f` | Активный сегмент, чип, hover на `--card-2`. Совпадает с ChatGPT `surface-quiet #2F2F2F`. |
| `--line` | `rgba(255,255,255,.08)` | Hairline 1px: границы карточек, разделители строк, сетка графика. |
| `--line-2` | `rgba(255,255,255,.14)` | Усиленная граница: hover-обводка, контролы (кнопки, поля, сегменты). |
| `--overlay` | `rgba(0,0,0,.45)` | Затемнение под модалкой/листом. Без `backdrop-filter`. |

### Текст

| Переменная | Значение | Роль и обоснование |
|---|---|---|
| `--text` | `#f2f2f2` | Основной текст. Не `#fff` — мягче, меньше гало; ≈14.7:1 на `--card`, ≈16:1 на `--bg`. |
| `--text-2` | `#b3b3b3` | Вторичный текст, подписи, метаданные. ≈7.9:1 на `--card`, ≈7.2:1 на `--card-2`. |
| `--text-3` | `#909090` | Третичный: единицы, оси, таймстемпы, disabled. ≈5.2:1 на `--card`, ≈4.7:1 на `--card-2`, ≈5.6:1 на `--bg` (нижняя граница AA). |
| `--text-inverse` | `#0d0d0d` | Текст на акцентной/светлой заливке. ≈8.0:1 на `--accent`. |

### Акцент и семантика

| Переменная | Значение | Роль и обоснование |
|---|---|---|
| `--accent` | `#6ea8fe` | Единственный акцент: фокус, активный таб, выбранная строка, primary-кнопка, линия графика. ≈7.4:1 на `--bg`, ≈6.8:1 на `--card`. |
| `--accent-hover` | `#8ab9fe` | Hover на акцентной заливке и акцентных ссылках. |
| `--accent-press` | `#5b97ee` | Pressed-состояние акцентной заливки. |
| `--accent-soft` | `rgba(110,168,254,.14)` | Заливка выбранной строки/таба/чипа, фон активного сегмента. |
| `--accent-line` | `rgba(110,168,254,.42)` | Обводка фокуса и активной карточки (кольцо 2px). |
| `--ok` | `#4cc38a` | Успех/норма. ≈8.1:1 на `--bg`. |
| `--ok-soft` | `rgba(76,195,138,.14)` | Фон бейджа «OK». |
| `--warn` | `#e3b341` | Предупреждение/высокая температура. ≈9.2:1 на `--bg`. |
| `--warn-soft` | `rgba(227,179,65,.14)` | Фон бейджа «Warn». |
| `--danger` | `#f0655a` | Опасность/перегрев/ошибка. ≈5.7:1 на `--bg`. |
| `--danger-soft` | `rgba(240,101,90,.14)` | Фон бейджа «Danger». |

**Обоснование акцента `#6ea8fe` (спокойный синий, один на всё):**

- **Fluent/WinUI:** синий — системный акцент Windows по умолчанию (`#0078D4`; в тёмной теме `AccentFillColorDefault` = `SystemAccentColorLight2` ≈ `#60CDFF`), а главный принцип Microsoft — «один цвет для интерактивных элементов». `#6ea8fe` — середина между `#60CDFF` (ярче и цианистее, «светится») и `#60a5fa` (плотнее): 7.4:1 на `--bg`, 6.8:1 на `--card`, тёмный текст на нём 8.0:1.
- **ChatGPT:** в тёмной теме единственный цветовой акцент — синий (`#66B5FF` — активные маркеры; `#3b82f6` в теме-реплике), остальное монохром.
- **Capy:** дефолтный акцент — «Capy blue» (changelog 0.6.0); **Hoplite:** акцент один и редкий («One thing per view»).
- **Почему не янтарный и не зелёный:** янтарь уже занят ролью `--warn` (и Ember `#FF3616` у Hoplite — это «внимание», а не «интерактивность»), зелёный уже `--ok`. Синий — единственный свободный hue, который читается как «интерактивное», а не как «статус».
- **Дозировка:** акцент — не более ~5% пикселей экрана; крупные площади — только `--accent-soft`; primary-кнопка — единственная акцентная заливка на экран.

### Радиусы

| Переменная | Значение | Где |
|---|---|---|
| `--r-win` | `8px` | Окно, диалог, флайаут (Fluent: 8px — top-level контейнеры; задание). |
| `--r-hero` | `16px` | Hero-карточка (главное число + статус). |
| `--r-card` | `14px` | Обычная карточка. |
| `--r-card-sm` | `12px` | Малая карточка, плитка-строка (Hoplite: единый радиус 12px). |
| `--r-inner` | `10px` | Вложенные блоки, поля, строки-плитки (ChatGPT: строка сайдбара 10px). |
| `--r-ctl` | `8px` | Кнопки, сегменты, иконки-кнопки. |
| `--r-pill` | `999px` | Только статус-пилюли и переключатели. |

Правило: вложенный радиус = внешний − 4; не больше трёх радиусов в одном блоке.

### Шрифты

| Переменная | Значение | Где |
|---|---|---|
| `--font-ui` | `"Segoe UI Variable Text", "Segoe UI Variable", "Segoe UI", system-ui, sans-serif` | Текст, строки, подписи, контролы. |
| `--font-display` | `"Segoe UI Variable Display", "Segoe UI Variable", "Segoe UI", sans-serif` | Заголовки и крупные числа (opsz включается автоматически). |
| `--font-mono` | `"Cascadia Mono", "Cascadia Code", Consolas, ui-monospace, monospace` | Только числа, единицы, ID, оси, технические значения. |

Примечание: WebView2 на Windows 11 отдаёт Segoe UI Variable; Cascadia Mono есть не на каждой машине (ставится с Windows Terminal) → fallback Consolas. Курсив и Bold не используем: только 400 / 500 / 600.

### Типографика (размер / line-height / вес)

| Роль | Размер/line-height | Вес | Приёмы |
|---|---|---|---|
| Hero-значение (главное число) | `44/44` | 600 Display | `tabular-nums`, tracking −0.02em; единица рядом — 13/500 `--text-3` |
| Заголовок окна | `22/28` | 600 Display | sentence case, tracking −0.01em |
| Заголовок секции | `18/24` | 600 Display | tracking 0 |
| Заголовок карточки / ключевое значение | `15/20` | 600 Text | `tabular-nums` для чисел |
| Основной текст, строки, подписи контролов | `13/18` | 400 (600 для акцента) | базовый размер UI |
| Вторичный текст, метаданные списков | `12.5/16` | 400 | `--text-2` |
| Caption, подписи карточек, чипы | `12/16` | 400–500 | минимальный размер связного текста (Fluent: 12px Regular) |
| Микро-мета: таймстемпы, единицы, тики осей | `11/14` | 500 | `--text-3`, `tabular-nums`, mono для единиц |
| Плотные числа таблиц/легенд | `10.5/14` | 500 | `tabular-nums`, `--text-2` |
| Overline-кикер секции | `10/12` | 600 | uppercase, letter-spacing .08em, `--text-3`; не для предложений |

Правила: `font-variant-numeric: tabular-nums lining-nums` для всех чисел; line-height display 1.0–1.05, заголовки 1.2–1.3, body 1.45–1.5, caption 1.33; 10–11px — только числа/единицы/таймстемпы/оси, никогда не для интерактивных подписей и предложений; длина строки 50–60 символов (Fluent).

### Иконки

- Сетка 16/18/20px; **stroke 1.5px** (16–18px), **1.6px** (20px+); round caps/joins; `currentColor`; без заливок и двухцветных иконок.
- Статус-точка — круг 6px; в навигации иконка 18px + подпись 13px; иконка-кнопка — 32×32, иконка 18px, радиус 8.
- Без эмодзи; системные глифы (Segoe Fluent Icons) — только если нет своей SVG.
- Иконка не единственный носитель смысла: подпись/тултип/`aria-label` обязательны.

### Сетка и отступы (4/8)

- Шкала: **4, 8, 12, 16, 20, 24, 32**.
- Окно: padding 16; gap между карточками 12; padding карточки 16; hero — 20–24; внутри карточки между заголовком и телом 8–12.
- Строка списка: высота 36–40 (плотная 32), padding 8–12 по горизонтали, разделитель — hairline `--line`.
- Контролы: высота 32 (компакт 28), primary 36–40; цель нажатия ≥ 32×32, лучше 36×36; между контролами 8.
- Hero-строка: 3–5 ключевых чисел в ряд; на 380px — сетка 2×2 или 3+2; каждое число — 22–28/600 + подпись 11–12 `--text-3`.
- Одна карточка = одна метрика/один смысл (Stats, Task Manager).

### Состояния, фокус, движение

- **hover:** `--card → --card-2`, `--card-2 → --card-3`; строка — `--card-2`; без `scale` и теней.
- **active/pressed:** возврат на ступень вниз (`--card-2 → --card`), 120ms.
- **selected:** `--accent-soft` + 2px акцентная планка слева (или 1px `--accent-line` по контуру); текст `--text`, иконка `--accent`.
- **focus-visible:** `box-shadow: 0 0 0 2px var(--accent-line)`; `outline: none` только при наличии кольца; срабатывает с клавиатуры/программного фокуса.
- **disabled:** `--text-3`, `opacity: .5`, `cursor: default`, hover отключён.
- **Длительности:** `--dur-1: 120ms` (hover/press), `--dur-2: 160ms` (табы, раскрытие, смена состояния), `--dur-3: 180ms` (hero-значение, тост, лист); `--ease: cubic-bezier(.2,0,0,1)`; `@media (prefers-reduced-motion: reduce)` → 0ms.
- Анимируем только `color`, `background-color`, `border-color`, `opacity`, `transform`; без `height/width`-анимаций и без bounce.

---

## Реализовано в ui/index.html (v7, ветка v6/design)

Фактические значения CSS-переменных в `ui/index.html` (совпадают с проектом выше с точностью до шага):

| Переменная | В коде |
|---|---|
| `--bg` | `rgb(var(--menu-rgb,23,23,23))` → `#171717`; `menuTint=wallpaper` подмешивает 10% сильно обесцвеченного цвета обоев (ключ `menuTint` сохранён) |
| `--card` / `--card-2` / `--card-3` | `#1f1f1f` / `#272727` / `#323232` |
| `--field` | `#141414` (поля ввода, select, трек сегментов) |
| `--line` / `--line-2` | `rgba(255,255,255,.07)` / `rgba(255,255,255,.13)` |
| `--text` / `--text-2` / `--text-3` | `#ececec` / `#a6a6a6` / `#717171` |
| `--accent` / `--accent-soft` / `--accent-line` | `#6ea8ff` / `rgba(110,168,255,.13)` / `rgba(110,168,255,.4)` |
| `--warn` / `--ok` / `--danger` | `#f0b35e` / `#7bd6a4` / `#ff8f8f` |
| радиусы | окно 8 (DWM/Region), hero 16, карточки/группы 14, плитки режимов и статы 12, иконка-тайл 9, поля/кнопки 8, pill 999 |
| шрифты | `--sans` = Segoe UI Variable Text → Segoe UI → Inter; `--display` = Segoe UI Variable Display; `--mono` = Cascadia Mono → Consolas |
| иконки | inline SVG 20×20, stroke 1.6–1.8, currentColor, без эмодзи (кроме текстового «✕» в кнопке завершения процесса — сохранён контракт check-ui) |
| окно меню | 380×760 логических px (было 380×690), настройки 640×780; футер прижат к низу (`margin-top:auto`) |
| без blur/градиентов | `backdrop-filter`/`background-image` не используются; `GlassWindow.ApplyRoundedWindow` больше не включает acrylic/DWM-блюр, фон окна `#171717` |

Proof-скриншоты (12 сценариев, headless Chromium, 380×760 / 640×780, DPR 2) снимает `docs/design-v7/shoot-ui.cjs`: `NODE_PATH='C:\Users\mopre\projects\MediaShelf\node_modules' node docs/design-v7/shoot-ui.cjs` → `~/.capy/work/v6-design-proof/`.

---

## Чего избегать

- **`backdrop-filter: blur()` и любое стекло** — полупрозрачные «стеклянные» карточки, шум-текстуры, обои/подложка окна (wallpaper glass). Это v6-подход; он снижает читаемость чисел и нагружает GPU в WebView2.
- **Разноцветные градиенты** — включая графы start/mid/end «светофором» как в btop, градиентный текст, «светящиеся» линии, диагональные блики и полосы.
- **Неон и glow** — цветные тени, `box-shadow` с акцентом, подсветка текста.
- **Тяжёлые тени** (`0 8px 24px+`) и тень как единственный разделитель слоёв — только hairline + тон.
- **Эмодзи** в UI (и как иконки, и в тексте); цветные/duotone-иконки; иконки-заливки.
- **Больше одного акцента** — второй «фирменный» цвет, акцент на неинтерактивных заголовках и фонах, акцентные градиенты, разные цвета для разных карточек.
- **Цвет как единственный носитель статуса** — красный/зелёный без подписи и иконки.
- **Пилюли на всё** — кнопки, поля и карточки-капсулы; `--r-pill` только для статусов и переключателей, карточки — 12–16.
- **Чистый `#000` как фон окна** (гало) и **чистый `#fff` для длинных текстов**; контраст выше ~15:1 не нужен.
- **Долгие и «прыгучие» анимации** — дольше 180ms, bounce/spring, parallax, shimmer-скелетоны, больше одной пульсации одновременно.
- **Mica / Acrylic / Mica Alt** и прочие системные «материалы» с прозрачностью.
- **Маркетинговые приёмы Hoplite** — градиентные блики по краям, заголовки 64px, «воздух» лендинга: у нас 380px рабочего инструмента.
- **Фейковые данные и украшательства** в пустых состояниях — выдуманные графики, «—» без причины, «скелетоны» вместо честного «Нет данных».

---

## Проверенные URL (сводка на 31.12.2026)

| URL | Статус | Что подтверждено |
|---|---|---|
| https://hoplite.sh | открылась | Лендинг; мокапы продукта (треды, лог, PR-панель), метаданные «4m/3h/12m», «Checks 10/10». |
| https://hoplite.sh/branding | открылась | Ink `#121212`, Ember `#FF3616` («keep it rare», «One thing per view»), Ground `#EAEAEA`, Funnel Display/Sans. |
| https://designmunk.com/hoplite/ | открылась | Замеры CSS: радиус 12px, отступы 6/16/28/48/96, тень `rgba(0,0,0,.04) 0 1px 2px`, цвета `#1A1A1A`/`#FF3616`/`#7C7C7C`/`#EAEAEA`, вес 400. |
| https://www.saasframe.io/examples/hoplite-landing-page | открылась | Описание страницы и тёмной панели «Secure by default» с единственной цветной линией. |
| https://bestsaas.design/inspiration/hoplite | открылась | «Minimalist · Monochrome / Dark Accents», «restrained colors». |
| https://getappdesign.md/designs/chatgpt | открылась | Замеры: `#212121`/`#171717`/`#2f2f2f`/`#414141`/`#cdcdcd`; кнопки 44px pill; сайдбар 36px/10px; composer 17/24; body 16/24; fine print 12/16. |
| https://opendesignmd.com/designs/chatgpt/ | открылась | Токены: canvas `#000`, rail `#181818`, surface `#212121`, surface-quiet `#2F2F2F`, elevated `#303030`, border `#414141`, ink-muted `#AFAFAF`, ink-soft `#CDCDCD`, accent-blue `#66B5FF`, accent-green `#66D492`; радиусы 1.75rem/0.5–0.75rem; «shadows minimal». |
| https://www.uiskillbook.com/design-md/openai.md | открылась | «No glassmorphism», «edges by hairline, not shadow», teal `#10a37f` как единственный бренд-акцент, тёмные `#212121`/`#171717`. |
| https://help.openai.com/en/articles/11958281-updating-your-visual-experience-on-chatgpt | открылась | Appearance/Contrast/Accent; синий — дефолтный акцент; нейтральный Black/White — опция. |
| https://hermesagent.com/marketplace/chatgpt-style | открылась | Неофициальная тема: `#181818`/`#1c1c1c`, синий `#3b82f6`, hairline-composer, метаданные только на hover. |
| https://crossframe.co/mac/chatgpt | открылась | Каталог 76 экранов Mac-приложения; токенов нет. |
| https://github.com/nisavid/chatgpt-linux/blob/main/DESIGN.md | открылась | Spacing 4/8/16, mono 11px, body 14px, label 12px, rounded 4/9999; «compact left navigation rail … dense conversation rows, subdued dividers». |
| https://capy.ai | открылась | Лендинг; токенов UI нет. |
| https://capy.ai/changelog | открылась | Список релизов (0.13.0, 0.14.x). |
| https://capy.ai/changelog/0.13.0 | открылась | «Refreshed design system»: recessed fields, floating rounded sheets, один стиль для rows/tables/sheets/dialogs. |
| https://capy.ai/changelog/0.6.0 | открылась | «Default accent is Capy blue»; тема = цвета + фон + эффект; Capy blue в бейджах/коде. |
| https://docs.capy.ai/plugins/ui | открылась | Примитивы (Stack/Card/Grid/Divider, Text/Heading/Badge/Stat/List/Row/Table/Chart/Sparkline/Progress/Empty), тона neutral/accent/success/warning/danger, gap 8/12. |
| https://brandfast.dev/brands/capy.ai | открылась | Бренд-палитра `#63C8C1`/`#339997`/`#267B7A`, Inter, base 8px (маркетинг, не тёмные токены). |
| https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry | открылась | 8px top-level, 4px in-page, 0px straight edges; `ControlCornerRadius` 4, `OverlayCornerRadius` 8. |
| https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography | открылась | Segoe UI Variable, wght/opsz, type ramp 12/16…68/92, Semibold вместо Bold, min 12/14, sentence case. |
| https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/color | открылась | Layering (важные поверхности светлее), accent sparingly, один цвет для интерактивности, дальтонизм ~8%. |
| https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering | открылась | Elevation 1/2/8/16/32/128, stroke 1px, pressed 2→1, слои base + content. |
| https://learn.microsoft.com/en-us/windows/apps/design/style/spacing | открылась | Gutters 8/12/16, Body/Caption/Body Strong. |
| https://learn.microsoft.com/en-us/windows/apps/develop/platform/xaml/xaml-theme-resources | открылась (контент отдан; сверху служебная плашка про авторизацию) | Theme resources, `SystemAccentColor`. |
| https://learn.microsoft.com/en-us/windows/apps/develop/ui/theming | открылась | `RequestedTheme`; акцент = `SystemAccentColor` по умолчанию. |
| https://fluent2.microsoft.design/shapes | открылась | Radius tokens 0/2/4/8/12/50%, stroke 1/2/3/4px, round caps, не скруглять у края. |
| https://s-iguchi09.github.io/articles/wpf-fluent-design-with-systemcolors/ | открылась | Замеры ThemeMode Dark/Light: `#202020`, `#0DFFFFFF`, `#FFFFFF`, `#C5FFFFFF`, `#F38064`; `SystemColors` не следуют теме. |
| https://github.com/lepoco/wpfui | открылась | Fluent для WPF: `FluentWindow`, `Card`, `Navigation`, темы. |
| https://pureinfotech.com/windows-11-new-task-manager-dark-mode/ | открылась | Левая панель, hero-контролы (CPU/GPU/память/диск/сеть), тёмная тема. |
| https://www.windowscentral.com/whats-new-task-manager-windows-11-version-22h2 | открылась | Скругления, mica, новая иконография, heatmap в акцентном цвете, дефолтный синий при нечитаемости. |
| https://www.bleepingcomputer.com/news/microsoft/hands-on-with-windows-11s-new-task-manager/ | открылась | Fluent UI/WinUI, левое меню, hero сверху (устройство + CPU/RAM). |
| https://github.com/exelban/stats | открылась | Модули CPU/GPU/RAM/Disk/Network/Sensors/Battery и т.д. |
| https://mac-stats.com/ | открылась | 13 виджетов (chart/number/gauge/dot…), «most demanding processes», ссылки на тёмные скриншоты. |
| https://github.com/aristocratos/btop | открылась | TUI-монитор, темы, конфиг. |
| https://github.com/aristocratos/btop/tree/main/themes | открылась | Список тем. |
| https://raw.githubusercontent.com/aristocratos/btop/main/themes/flexoki-dark.theme | открылась | `main_bg #100F0F`, `main_fg #CECDC3`, `title #FFFCF0`, `hi_fg #DA702C`, `selected_bg #403E3C`, `inactive_fg #575653`, `graph_text #878580`, `meter_bg #343331`, `div_line #403E3C`. |
| https://raw.githubusercontent.com/aristocratos/btop/main/themes/tokyo-night.theme | открылась | `main_bg #1a1b26`, `main_fg #cfc9c2`, `hi_fg #7dcfff`, `selected_bg #414868`, `inactive_fg #565f89`, рамки `#565f89`. |
| https://raw.githubusercontent.com/aristocratos/btop/main/themes/Default.theme | **404** | Файла нет (Default встроен в бинарь); не использован. |
| https://docs.rs/teksilo-theme-fluent/latest/teksilo_theme_fluent/palette/index.html | открылась | Транскрипция WinUI `Common_themeresources_any.xaml`: дефолтный акцент Windows `#0078D4`, тёмный `AccentFillColorDefault` = `SystemAccentColorLight2`. |
