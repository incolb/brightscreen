# Test BrightScreen on a Windows display

A five-minute check for Windows 10 and 11 x64. The aim is to learn which display changes, whether the setting survives a window reopen, and whether you can restore the original brightness. One screen is enough. No coding is required.

## Offline report

[Download the report form](https://github.com/incolb/brightscreen/raw/refs/heads/main/docs/display-check.html) and open the saved HTML file in a browser. You can also open [the file on GitHub](display-check.html) and use **Download raw file**. The gray steps provide a fixed reference to look at while testing. They do not measure brightness. Choose a language, fill in your observations and save the Markdown file before closing the page. No results are sent automatically.

<a id="ozbekcha"></a>
## O‘zbekcha

[Sinov faylini saqlang](https://github.com/incolb/brightscreen/raw/refs/heads/main/docs/display-check.html), brauzerda oching va **O‘zbekcha** tilini tanlang. BrightScreen’da dastlabki qiymatni yozib oling. Yorqinlikni ozgina o‘zgartiring. Boshqa ekran ham o‘zgardimi? Panelni yopib, qayta ochganda qiymat saqlandimi? Avvalgi sozlamalarni tiklang. Sinamagan bandlarni **Tekshirilmadi** holatida qoldiring. Hisobotni saqlash uchun **.md saqlash** tugmasini bosing. Sahifa ma’lumotlarni yubormaydi.

<a id="russian"></a>
## Русский

[Сохраните форму](https://github.com/incolb/brightscreen/raw/refs/heads/main/docs/display-check.html), откройте её в браузере и выберите **Русский**. Запишите исходную яркость, немного измените её в BrightScreen и проверьте второй экран. Сохранилось ли значение после повторного открытия панели? Верните исходные настройки. Для пропущенных шагов оставьте **Не проверялось**. Нажмите **Сохранить .md**. Форма ничего не отправляет автоматически.

## Before you start

1. Save your work. Note the current brightness on each screen and the selected profile. Avoid testing during color-critical work or a presentation.
2. Note your [release tag](https://github.com/incolb/brightscreen/releases) and package (Setup, portable, ZIP or local build). If you built from source, use the commit ID. Check the app version again if it updates.
3. In Settings, check the configured emergency reset shortcut. The default is `Ctrl + Alt + R`. A reset affects all monitors and may differ from your starting settings.
4. Choose a comfortable starting level. Stay well away from zero. If the image becomes hard to read, stop and use the reset shortcut if needed. Skip any step that is unsuitable for your setup.

## Checks

| ID | Action | What to observe |
| --- | --- | --- |
| A | Select one screen in BrightScreen. Change brightness by about five points within your comfortable range. | Record the slider value before and after. Did the visible brightness change in the same direction? |
| B | With two extended displays, repeat A for the other screen. Skip this on a single or mirrored display. | Did the selected screen change? Did the other screen change too? |
| C | Close the panel to the tray, then reopen it from the tray. Select the same screen again. | Compare the visible brightness and slider value with A or B. Note any jump or duplicate window. |
| D | Optional. If you normally put this PC to sleep, wake it and wait ten seconds. | Check the selected screen, value and image. Record any change in HDR or power source. |
| E | Restore each original setting manually. | Check that the image and values are back to your starting point. |

An observed change in the image does not identify whether the hardware backlight or a software adjustment was used. Only report a control method if you can verify it. If a monitor has its own on-screen brightness menu, its reading is an optional extra observation.

## Share the result

Copy this block into a reply to the person who invited you. For a problem, first [search existing issues](https://github.com/incolb/brightscreen/issues) and add new evidence to a matching issue. Otherwise [open a report](https://github.com/incolb/brightscreen/issues/new/choose). Successful checks can be shared privately with the maintainer.

```text
Release or commit / package:
Windows 10 or 11 / build:
Display type / model (optional) / connection / HDR:
Single, extended or mirrored:
A. Slider before and after / visible result:
B. Other screen affected:
C. Reopened panel:
D. Wake from sleep:
E. Restored starting values:
Reproduced on how many attempts:
```

Write “skipped” for checks you did not run. Leave out serial numbers, raw EDID, device IDs, usernames, full logs and work files. Crop any screenshots to the controls being discussed. Public issues can be read by anyone.
