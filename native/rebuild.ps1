$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /win32icon:dragon.ico /target:winexe /platform:x64 /codepage:65001 /out:UT-TFM.exe /resource:industrial.jpg /resource:maps.json /resource:../data/tasks.json,tasks.json /resource:../data/sync.json,sync.json /resource:hazards.json /resource:license.txt /reference:"$fw\WPF\PresentationFramework.dll" /reference:"$fw\WPF\PresentationCore.dll" /reference:"$fw\WPF\WindowsBase.dll" /reference:System.Xaml.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll Overlay.cs


