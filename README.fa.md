# راهنمای فارسی MT5-AutoTrading-Monitor

این برنامه در پس‌زمینهٔ ویندوز ۱۰ و ۱۱ نسخهٔ x64 اجرا می‌شود و یک نصب مشخص از MetaTrader 5 را پایش می‌کند. نسخهٔ فعلی فقط پایش می‌کند. چون نمایش دکمهٔ Algo Trading و ثبت رویداد در Journal ممکن است با تأخیر به‌روز شوند، برنامه وضعیت واقعی مجوز را `UNKNOWN` گزارش می‌کند و بازیابی خودکار انجام نمی‌دهد.

## نصب یک‌باره و اجرای خودکار

۱. بستهٔ ZIP ویندوز را دانلود و کامل استخراج کنید. [دانلود نسخهٔ ۱.۰.۰](https://github.com/rrez2002/MT5-AutoTrading-Monitor/releases/download/v1.0.0/MT5-AutoTrading-Monitor-win-x64.zip)

۲. در پوشهٔ استخراج‌شده PowerShell را با همان حساب ویندوزی باز کنید که MT5 را اجرا می‌کند. در دستور زیر مسیر فایل `terminal64.exe` نصب خودتان را وارد کنید.

```powershell
.\scripts\Install.ps1 -TerminalPath 'C:\Program Files\MetaTrader 5\terminal64.exe'
```

۳. بعد از پایان نصب می‌توانید PowerShell را ببندید. نصب‌کننده مانیتور را همان لحظه اجرا می‌کند و یک وظیفه در Windows Task Scheduler می‌سازد. مانیتور هنگام باز و بسته شدن MT5 در پس‌زمینه می‌ماند و پس از ری‌استارت ویندوز، با ورود به همان حساب کاربری دوباره اجرا می‌شود. از زمان ورود به حساب، پنجرهٔ MT5 برای پایش در دسترس قرار می‌گیرد. معمولاً دسترسی Administrator لازم نیست.

اگر نصب‌کننده پوشهٔ Journal را پیدا نکرد، در MT5 از گزینهٔ **File → Open Data Folder** مسیر پوشه را بردارید و نصب را با پارامتر `-DataFolder` تکرار کنید.

```powershell
.\scripts\Install.ps1 -TerminalPath 'D:\MT5\terminal64.exe' -DataFolder 'D:\MT5'
```

## بررسی اجرا بعد از ری‌استارت

بعد از ورود به ویندوز، دستور زیر را اجرا کنید. وضعیت `Running` یعنی وظیفهٔ مانیتور در حال اجراست.

```powershell
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
Get-ScheduledTask -TaskName "MT5-AutoTrading-Monitor-$sid" | Select-Object TaskName, State
```

برای دیدن گزارشی از وضعیت فعلی مانیتور از دستور زیر استفاده کنید.

```powershell
$monitor = "$env:LOCALAPPDATA\MT5-AutoTrading-Monitor"
& "$monitor\MT5-AutoTrading-Monitor.exe" --once | Out-String
```

`Target.Availability` وضعیت ترمینال هدف را نشان می‌دهد. `Target.Toolbar` مقدار خوانده‌شده از نوار ابزار است و `LastJournalEvent` آخرین رویداد ثبت‌شدهٔ روشن یا خاموش شدن را همراه با زمان آن نشان می‌دهد. گزارش‌های پس‌زمینه در فایل‌های `*.jsonl` و خطاهای شروع در `last-error.txt` داخل پوشهٔ `%LOCALAPPDATA%\MT5-AutoTrading-Monitor` قرار می‌گیرند.

اجرای فایل ویندوزی با MT5 تحت Wine بررسی شده است. شروع خودکار بعد از ری‌استارت روی ویندوز بومی هنوز تأیید نشده است. [نتایج آزمون](verification.md)

## حذف برنامه و اجرای خودکار

در همان پوشهٔ استخراج‌شده اجرا کنید.

```powershell
.\scripts\Remove.ps1
```

این دستور وظیفهٔ ویندوز را متوقف و حذف می‌کند و فایل اجرایی و تنظیمات نصب‌شده را پاک می‌کند. برای پاک کردن گزارش‌ها هم پارامتر `-DeleteLogs` را اضافه کنید.

[راهنمای انگلیسی و جزئیات فنی](README.md)
