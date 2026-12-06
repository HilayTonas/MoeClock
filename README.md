# MoeClock

Виджет часов для рабочего стола GNOME Shell 50. Время собирается из
анимированных GIF-цифр `0.gif`…`9.gif`.

Исходные GIF лежат прямо в расширении (`assets/source`). Цифры заранее
разложены на PNG-кадры (`assets/frames`), а тайминги кадров сохранены в
`assets/digits.json`. Поэтому анимация не зависит от GIF-декодера GNOME Shell
и проигрывается точно с исходными задержками.

## Установка

```sh
git clone https://github.com/zerftein/MoeClock.git \
  ~/.local/share/gnome-shell/extensions/moeclock@zerftein.github.io
gnome-extensions enable moeclock@zerftein.github.io
```

Если GNOME Shell не увидел расширение сразу, перезапустите сессию
(в Wayland — выйти и войти снова).

## Настройки

```sh
gnome-extensions prefs moeclock@zerftein.github.io
```

Можно изменить масштаб, показ секунд/даты, мигание двоеточия,
подложку и формат времени (системный / 24 ч / 12 ч).

Виджет можно свободно перетаскивать мышью по рабочему столу — позиция
сохраняется автоматически. Кнопка «Сбросить положение» в настройках
возвращает часы в центр экрана.

По умолчанию виджет расположен по центру основного монитора и показывает
часы и минуты с датой под ними. Секунды отключены.

## Сборка

Зависимости: `gnome-shell` (для `gnome-extensions` и `glib-compile-schemas`)
и Python 3 с Pillow для пересборки кадров.

```sh
# 1. Пересобрать кадры из GIF (нужно только если менялись assets/source)
python3 tools/build_assets.py

# 2. Скомпилировать схему настроек
glib-compile-schemas schemas

# 3. Собрать zip-пакет расширения
gnome-extensions pack --force \
  --schema=schemas/org.gnome.shell.extensions.moeclock.gschema.xml \
  --extra-source=assets \
  --out-dir=. .

# 4. Установить пакет
gnome-extensions install --force \
  moeclock@zerftein.github.io.shell-extension.zip
```

Либо те же шаги через Makefile:

```sh
make assets   # пересобрать кадры
make pack     # схема + zip-пакет
make install  # установить zip
```

## Обновление кадров

Если исходные GIF-файлы изменились, замени `assets/source/0.gif`…`9.gif`
и пересобери кадры:

```sh
python3 tools/build_assets.py
```

Скрипт читает `assets/source` (или путь, переданный аргументом) и заново
создаёт `assets/frames` и `assets/digits.json`.

## Технические детали

- Расширение добавляет актёра в `Main.layoutManager._backgroundGroup`,
  поэтому виджет находится над обоями, но под окнами приложений.
- Кадры загружаются в `St.ImageContent` (Cogl-текстуры), а не рисуются через
  Cairo на каждом кадре. Это дёшево и даёт чёткое масштабирование с фильтром
  `NEAREST`.
- Таймер часов обновляет цифры раз в секунду; каждая цифра независимо
  проигрывает цикл кадров со своими задержками.
- При отключении расширения все актёры, таймеры и настройки освобождаются.

## Лицензия

GPL-2.0-or-later. См. `LICENSE`.
