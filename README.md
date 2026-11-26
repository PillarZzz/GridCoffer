# 方格匣 · GridCoffer

一个按网站整理多账号的 Windows 本地密码本。选中 Google，就能在同一张表里看到它的所有账号。「其他」可以建自己的表格，记设备、序列号或任何需要按行查找的资料。

[下载 Windows 便携版](https://github.com/PillarZzz/GridCoffer/releases/latest/download/GridCoffer-Windows.zip) · [查看发行说明](https://github.com/PillarZzz/GridCoffer/releases)

![方格匣中同一网站的两个示例账号](docs/screenshots/accounts.png)

## 开始使用

在装有 .NET Framework 4.8 或更高版本的 Windows 10 或 11 上使用。解压便携包，双击 `GridCoffer.exe`。第一次打开时设一个打开密码，之后输入正确密码即可自动解锁。

1. 在「添加第一个账号」里填网站名称、账号和密码。需要备注就打开「使用备注」，需要恢复邮箱等字段就点「加一列」。
2. 在左侧选中网站，点「添加账号」或「添加一行」即可继续录入。多个网站可以按文件夹归类。
3. 在表里单击账号、密码或登录网址即可复制完整内容。双击格子可修改，Enter 保存，Esc 取消。双击网站名可编辑该行整条记录。

## 自定义表格

点「其他」→「新建表格」，给表格和每一列起名，再点「添加记录」。可以拖动列标题换序，也可以在「设置表格」里改列名、添加或删除列。

![用自定义列保存的设备清单](docs/screenshots/other.png)

## 本机数据与备份

- 账号、密码和自定义表格保存在 `%LOCALAPPDATA%\账号本\账号本.kdbx`。从旧版「账号本」升级时，关闭旧版再启动方格匣，继续用原来的打开密码。
- 「更多」→「备份账号本」可保存加密备份。要在另一台电脑恢复，先创建新的账号本，再通过「更多」→「导入密码文件」选中备份，输入备份原来的打开密码。备份保留备份时使用的密码。
- 日常录入、搜索、复制和解锁都能离线完成。点「联网获取官方图标」时，程序会访问网站和图标地址。你也可以直接使用内置图标或本地图片。
- 「更多」→「导入 CSV 表格」支持带表头的 UTF-8 文件。在账号视图中按网站导入，在「其他」中按原表头导入自定义记录。

## 从源码构建

在 Windows 上安装 .NET Framework 4.8 与 Python 3，在仓库根目录运行以下命令。构建脚本使用系统的 C# 编译器及仓库内附的 KeePassLib 源码，成品位于 `build\GridCoffer.exe`。

```powershell
py -3 build.py
```

构建后可运行 `py -3 tests/run.py`。测试在独立的 Windows 桌面和剪贴板中使用虚构账号。要验证旧版兼容性，也可以运行 `py -3 tests/run.py "旧版路径\账号本.exe"`，传入 1.1 版程序来生成测试用的旧数据库。

## 许可证

方格匣的程序代码按 GNU GPL 第 2 版或更新版本（`GPL-2.0-or-later`）发布。仓库附有 [GPL 许可全文](LICENSE)、[KeePass 原始版权声明](COPYING.txt) 和 [第三方组件与图标说明](THIRD_PARTY.md)。
