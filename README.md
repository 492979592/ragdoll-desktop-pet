# 布偶猫桌宠

一只坐在键盘前陪你打字的 Windows 桌宠。光标移到附近，它会抬眼看你。摸摸猫头，它会眯起眼，右爪还搭在画面左侧的小鼠标上。

[下载 Windows x64 版（ZIP）](https://github.com/492979592/ragdoll-desktop-pet/releases/download/v1.9.2/Ragdoll-Desktop-Pet-1.9.2-Windows-x64.zip)

![布偶猫跟随鼠标、被摸头、打字和睡觉的动作预览](docs/preview.gif)

## 下载与使用

1. 下载上方的 ZIP，右键选择「全部解压缩」。
2. 双击解压后的 `布偶猫桌宠.exe`，小猫会出现在桌面左下角。适用于 Windows 10 和 Windows 11 的 x64 电脑。
3. 按住猫咪拖动可以换位置。右键单击猫咪，可以调整大小、分别开关键盘和鼠标气泡，或退出桌宠。

如果正在用旧版，先右键单击猫咪，选择「退出布偶猫」，再打开新版。电脑从睡眠恢复或解锁后，桌宠会自动恢复动画和键鼠响应，并保留位置、大小及气泡设置。

## 和猫互动

- 打字时，猫爪会落到对应的字母区域，按键名从键盘上飘起来。退格和删除由同一只爪完成。
- 鼠标移动时，画面里的小鼠标跟着滑动。光标靠近，猫才转头；光标停下，它会把注意力放回键盘或回到待机。点击鼠标也有独立气泡。
- 待机时它会挠耳、摇头或抖毛。键盘和鼠标静止满一分钟，它会睡着，再次操作就会醒来。

## 输入与隐私

桌宠通过 Windows Raw Input 在本机响应键鼠事件，按键名称只用来绘制短暂的气泡。程序不保存或上传按键记录。系统将当前控件标记为密码框时，桌宠会隐藏键盘气泡。分享屏幕时，可以在猫咪的右键菜单中关闭「显示键盘气泡」。

## 从源码构建

在 Windows x64 上，用 PowerShell 进入仓库根目录。构建脚本使用本机 .NET Framework 4.x 的 C# 编译器和 WPF 程序集，将角色图层嵌入单个 EXE。

```powershell
.\src\Build.ps1 -AssetDirectory .\assets -OutputFile .\build\布偶猫桌宠.exe -HeadX 0.54 -HeadY 0.25 -HeadRadiusX 0.223 -HeadRadiusY 0.201
```

生成的程序位于 `build\布偶猫桌宠.exe`。四个 `Head` 参数定义可摸头区域的中心与半径，使用相对于角色画布宽高的比例。

这只布偶猫的桌面互动灵感来自 [Chingyim 的 Clack-Clack](https://github.com/Chingyim/Clack-Clack)。
