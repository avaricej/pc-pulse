PC Pulse 1.2.0 • Сторонние компоненты

Авторский код PC Pulse распространяется по лицензии MIT из файла LICENSE.
Для перечисленных ниже компонентов действуют их собственные условия.
Копии лицензий и уведомлений включены в поставку. Чтобы сохранить их
из отдельного EXE, запустите PCPulse.exe --licenses.

Исходный код PC Pulse, сценарий сборки и список точных версий
https://github.com/avaricej/pc-pulse/tree/v1.2.0
https://github.com/avaricej/pc-pulse/blob/v1.2.0/dependencies/packages.lock.json

Сборка включает неизменённые управляемые библиотеки как отдельные
ресурсы EXE. Для замены библиотеки при повторной сборке укажите путь
к совместимой DLL в build.ps1 на этапе добавления ресурса PCPulse.Lib.
Для LibreHardwareMonitorLib та же DLL служит ссылкой компилятора.
Сохраните исходное имя DLL и запустите ./build.ps1 -Package.
Изменение библиотек для собственного использования и отладка таких
изменений разрешены на условиях соответствующих лицензий.

LibreHardwareMonitor и вспомогательные компоненты • MPL-2.0

Исходный код компонентов этой группы доступен на условиях Mozilla
Public License 2.0. Ссылки ведут к ревизиям, указанным в пакетах NuGet.

LibreHardwareMonitorLib 0.9.6 • LibreHardwareMonitor
https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701
Лицензия — LibreHardwareMonitor-LICENSE.txt
Дополнительные условия — LibreHardwareMonitor-THIRD-PARTY-NOTICES.txt

BlackSharp.Core 1.0.7 • Copyright (c) 2025 Florian K.
https://github.com/Blacktempel/BlackSharp/tree/c70b735c6cec123ee8a046ac4a0bc6c606f52cf0
Лицензия — BlackSharp.Core-LICENSE.txt

DiskInfoToolkit 1.1.2 • Florian K.
https://github.com/Blacktempel/DiskInfoToolkit/tree/25319eae5781e75bcf141e844ceab2afe94d40ea
RAMSPDToolkit-NDD 1.4.2 • Florian K.
https://github.com/Blacktempel/RAMSPDToolkit/tree/3b47b960e0830fef344624ad5e389675d5f0a1ce
Общий текст лицензии — DiskInfoToolkit-RAMSPDToolkit-LICENSE.txt

PawnIO.Modules 0.2.2 • LGPL-2.1-or-later

В LibreHardwareMonitorLib включены модули для PawnIO.
Copyright (C) 2023, 2025 namazso
Copyright (C) 2025 Steve-Tech
Copyright (C) 2025 Adam Honse
GNU Lesser General Public License 2.1 — PawnIO.Modules-COPYING.txt

Исходники модулей и файлы сборки
https://github.com/avaricej/pc-pulse/releases/download/v1.2.0/PawnIO.Modules-0.2.2-source.zip
https://github.com/namazso/PawnIO.Modules/tree/e12a858d952461ee2e919897cacbff7f905fe370
Подтверждение версии модулей в LibreHardwareMonitor
https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/pull/2174

Драйвер PawnIO в комплект PC Pulse не входит. Сайт проекта — https://pawnio.eu/

HidSharp 2.6.4 • Apache-2.0

Copyright 2010-2025 James F. Bellinger
Лицензия — HidSharp-LICENSE.txt
https://software.seekye.com/hidsharp
https://software.seekye.com/files/oss/hidsharp/HIDSharp264.zip
https://www.nuget.org/packages/HidSharp/2.6.4

Библиотеки Microsoft • MIT

Copyright (c) .NET Foundation and Contributors
© Microsoft Corporation. All rights reserved.
Лицензия — Microsoft-LICENSE.txt
Версии ниже соответствуют графу NuGet для .NET Framework 4.8, win-x64.
Для System.Management используется системная сборка .NET Framework.

System.Buffers 4.6.1, System.Numerics.Vectors 4.6.1
https://github.com/dotnet/maintenance-packages/tree/6b84308c9ad012f53240d72c1d716d7e42546483

System.Memory 4.6.3, System.Runtime.CompilerServices.Unsafe 6.1.2
https://github.com/dotnet/maintenance-packages/tree/f62ca0009b038cab4725a720f386623a969d73ad

System.CodeDom 10.0.2, System.Management 10.0.2
https://github.com/dotnet/dotnet/tree/44525024595742ebe09023abe709df51de65009b
System.Threading.AccessControl 10.0.3
https://github.com/dotnet/dotnet/tree/c2435c3e0f46de784341ac3ed62863ce77e117b4
Уведомления этих трёх пакетов — Microsoft-10-NOTICES.txt

System.Security.AccessControl 6.0.0
https://github.com/dotnet/runtime/tree/4822e3c3aa77eb82b2fb33c9321f923cf11ddde6
Уведомления — Microsoft-6-NOTICES.txt

System.Security.Principal.Windows 5.0.0
https://github.com/dotnet/runtime/tree/cf258a14b70ad9069470a108f13765e0e5988f51
Уведомления — Microsoft-5-NOTICES.txt
