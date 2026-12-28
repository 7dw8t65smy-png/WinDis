[![WinDis — оболочка для Windows 11. Смотреть промо, 40 секунд](docs/media/cover.jpg)](https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-FullHD.mp4)

<p align="center">
  <strong><a href="https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-5.0.2-win-x64.zip">Скачать WinDis 5.0.2</a></strong>　·　
  <a href="https://github.com/7dw8t65smy-png/WinDis/releases/tag/v5.0.2">Релиз</a>　·　
  <a href="https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-FullHD.mp4">Промо в Full HD</a>　·　
  <a href="https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-4K.mp4">Промо в 4K</a>
</p>

# WinDis

Привычные приложения Windows в рабочем пространстве в стиле macOS. Подведите курсор к нижнему краю экрана, чтобы вызвать Dock. Нажмите клавишу Windows и начните вводить название программы. Звук, сеть и управление воспроизведением доступны в верхней строке меню.

**Windows 11 x64** · Русский интерфейс · C# / WPF / C++ · [Как установить](#установка) · [Как вернуть Windows](#восстановление)

[![Рабочий стол WinDis с Finder, Dock и пунктом управления](docs/media/desktop.jpg)](docs/media/desktop.jpg)

## Интерфейс

| [**Launchpad**](docs/media/launchpad.jpg) | [**Настройки**](docs/media/sound.jpg) |
| :--- | :--- |
| [![Приложения и категории](docs/media/launchpad.jpg)](docs/media/launchpad.jpg) | [![Громкость и выбор системной звуковой схемы](docs/media/sound.jpg)](docs/media/sound.jpg) |
| Найдите программу по названию или выберите категорию. | Выберите обои, настройте значки и включите звуковую схему WinDis. |

[**Finder крупным планом**](docs/media/finder.png)　·　[**Пункт управления крупным планом**](docs/media/control.png)

Галерея собрана из снимков окон публичной сборки с демонстрационными данными. Значки установленных программ и доступные элементы управления зависят от компьютера.

## WinDis в движении

[![Анимированный обзор Dock, Finder, Launchpad и пункта управления](docs/media/tour.webp)](https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-FullHD.mp4)

[Full HD · 69,5 МБ](https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-FullHD.mp4)　·　[4K · 636,8 МБ](https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-4K.mp4)　·　40 секунд со звуком

В проморолике показана авторская конфигурация. В публичной версии используются собственные системные значки и короткие звуковые эффекты WinDis. Внешний вид некоторых элементов отличается.

## Установка

1. Скачайте [WinDis-5.0.2-win-x64.zip](https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/WinDis-5.0.2-win-x64.zip). Проверьте SHA-256 по [файлу контрольных сумм](https://github.com/7dw8t65smy-png/WinDis/releases/download/v5.0.2/SHA256SUMS.txt).
2. Распакуйте папку целиком в постоянное место с правом записи, например в `%LOCALAPPDATA%\WinDis`. Если уже используете WinDis, сначала выполните восстановление в предыдущей версии.
3. Откройте **WinDis.exe**. Выберите **«Нет»**, чтобы посмотреть настройки без активации, или **«Да»**, чтобы включить оболочку для текущей учётной записи.
4. По желанию откройте **Настройки → Звук** и включите звуковую схему WinDis. Команда `.\Tools\Shortcuts.ps1` добавляет ярлыки запуска на рабочий стол и в меню «Пуск».

> [!IMPORTANT]
> Активация меняет обои, прозрачность и оформление значков, включает автозапуск, скрывает основную панель задач и назначает одиночное нажатие клавиши Windows для Launchpad. Сохраните папку `State` и не перемещайте WinDis до восстановления.

Нужны .NET Framework 4.8, PowerShell и Windows Script Host с поддержкой VBScript. Сборка без цифровой подписи. Если политика компьютера блокирует запуск, сохраните настройки защиты. Для первого знакомства рекомендуем отдельную учётную запись Windows.

## Восстановление

Завершите операции с файлами в Finder. Откройте ярлык **WinDis - Restore Windows** на рабочем столе или файл **Restore.vbs** в каталоге WinDis. Если ярлык недоступен, запустите в PowerShell из папки приложения следующую команду.

```powershell
.\Restore-WinDis.ps1
```

Дождитесь завершения восстановления. Если появились предупреждения, сохраните папку приложения вместе с `State` для диагностики. Перед удалением проверьте обои, панель задач и системные звуки. Ярлыки запуска, добавленные вручную через `Shortcuts.ps1`, можно удалить отдельно.

## Сборка из исходников

Понадобятся Windows 11 x64 с запущенным Проводником, .NET Framework 4.8, Visual Studio Build Tools 2022 с компонентами разработки классических приложений на C++ и Windows SDK. Используйте отдельную чистую папку.

```powershell
git clone https://github.com/7dw8t65smy-png/WinDis.git
cd WinDis
.\Tools\Build.ps1
.\Tools\Check.ps1
.\Tools\Package.ps1
```

Сборка создаёт 11 исполняемых файлов. Проверки охватывают меню, Dock, поиск, операции с файлами, настройки и размещение окон. Они создают локальные снимки интерфейса и не активируют оболочку. Готовый ZIP появится в папке `Dist`.

<details>
<summary><strong>Структура проекта</strong></summary>

| Папка | Содержимое |
| --- | --- |
| `Desktop` | Строка меню, рабочий стол, обои и стили значков |
| `Dock` · `Launchpad` | Панель приложений, категории и поиск |
| `Finder` · `Trash` | Файловый менеджер и корзина |
| `ControlCenter` | Пункт управления и системные настройки |
| `Guard` · `Keys` | Поведение панели задач, рабочего стола и клавиши Windows |
| `Shared` · `assets` | Лаунчер, оформление, значки и звуки |
| `Tools` | Сборка, проверки, упаковка и генератор звуковых эффектов |

</details>

## Обратная связь

[Сообщить об ошибке](https://github.com/7dw8t65smy-png/WinDis/issues/new) · Укажите версию Windows, масштаб экрана и шаги для воспроизведения. Перед отправкой удалите личные данные со снимков. Не прикладывайте содержимое папки `State`.

WinDis — независимый проект. Apple и Microsoft не участвуют в его разработке. Названия и товарные знаки принадлежат их владельцам. Отдельная лицензия на распространение исходного кода не выбрана.
