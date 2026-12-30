# Cat Cursor Kuki 1.4.7

Модифицированная Windows-версия Cat Cursor от brocketdesign.

Для сборки нужны Windows, .NET SDK и targeting pack .NET Framework 4.8.
Из корня проекта выполните в PowerShell

    dotnet build windows/CatCursor.csproj -c Release

Программа появится в windows/bin/Release/net48/Cat Cursor.exe.
Языки и звуки встроены в EXE. Исходник шейдеров находится в windows/cat.hlsl.
После изменения шейдеров удалите из папки windows три файла .cso перед сборкой, чтобы программа компилировала новый HLSL при запуске.
