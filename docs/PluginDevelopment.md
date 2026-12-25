# Toppeting 插件开发说明

本目录用于放置本地插件。主程序启动时会扫描 `Plugins/` 下的每个子目录，读取 `config.json`，在右键菜单中生成插件按钮，并在点击时启动对应程序。

> 插件协议、分发规则与插件开发协议后续会在独立的插件仓库发布；本文只描述当前版本的接口与运行方式。

## 一、目录结构

```
Plugins/
└─ 你的插件目录/              # 目录名必须与 config.json 的 id 完全一致
   ├─ config.json            # 插件配置（必需）
   ├─ main.exe               # 启动程序（launchPath 指向它）
   ├─ main.bat               # 或 .bat / .cmd 脚本
   ├─ main.py                # 或由 arguments 传入的脚本
   ├─ runtime/               # 可选：插件自带的运行时（如 python）
   │  ├─ python.exe
   │  └─ Lib/site-packages/
   └─ Icon/
      └─ icon.png            # 可选图标
```

- 插件文件夹名必须与 `config.json` 的 `id` 相同，否则会出现“能扫描到但启动失败”
- `launchPath` 必须是插件目录内的相对路径，且文件真实存在
- `.bat` / `.cmd` 会通过 `cmd.exe /c` 启动
- **工作目录固定为插件自身目录**，所以 `arguments` 里可以直接写 `main.py` 这类相对路径
- 需要额外运行时时（例如 Python 插件），把它放在插件目录内，由 `launchPath` 指向，不要在插件里依赖用户电脑上已装的环境

## 二、config.json

| 字段 | 必填 | 类型 | 说明 |
|---|---|---|---|
| `id` | 是 | string | 插件唯一标识，同时必须是插件文件夹名 |
| `name` | 否 | string | 菜单按钮显示名称 |
| `version` | 否 | string | 版本号，仅用于展示 |
| `launchPath` | 是 | string | 相对插件目录的可执行文件路径 |
| `arguments` | 否 | string | 启动参数，整串传给进程 |
| `author` | 否 | string | 作者 |
| `key` | 是（连接校验用） | string | 必须与主程序 `AQPluginServer` 中的 8 位 key 一致 |
| `icon` | 否 | string | 相对插件目录的图片路径，支持 PNG/JPG |

示例：

```json
{
  "id": "MyPlugin",
  "name": "我的插件",
  "version": "1.0.0",
  "launchPath": "runtime/python.exe",
  "arguments": "main.py",
  "author": "YourName",
  "key": "48271096",
  "icon": "Icon/icon.png"
}
```

## 三、启动与生命周期

1. 打开插件面板（点击右键菜单里的插件按钮）时才扫描 `Plugins/`，读取每个子目录的 `config.json`；根目录不存在时会自动创建空目录
2. 扫描阶段**不校验 key**，只校验 id、目录名与 `launchPath`
3. 点击右键菜单中的插件按钮时启动对应程序
4. 同一个 `id` 的插件已在运行时会跳过重复启动
5. 主程序退出时会尝试终止已启动的插件进程
6. 子角色进程不会启动插件服务器，避免 8799 端口冲突

## 四、连接与鉴权

| 项 | 值 |
|---|---|
| 地址 | `127.0.0.1`（仅本机回环） |
| 端口 | `8799`（`AQPluginServer.listenPort`） |
| 协议 | TCP 长连接，UTF-8，按换行符 `\n` 分帧 |
| 鉴权 | 连接后第一行发送 8 位 key |
| 超时 | 5 秒内未发送 key 会被断开 |

**第一行必须是裸 key 字符串**，不是 JSON：

```
48271096\n
```

- key 来源：插件 `config.json` 的 `key` 字段
- 主程序端：内置访问 key（见上方示例），仅用于避免其他程序误连
- 两边必须一致；修改后需要同步
- 鉴权通过后，后续每行一条 JSON 指令
- 连接是**单向**的：Unity 不会回发响应或事件；`audio_peak` 只在主程序内部触发事件

## 五、指令格式

每行一条 JSON，字段名为 `command` 与 `params`（不是 `type` / `param`）。
`command` 会被转为小写匹配；未知指令只记录警告，不会断开连接。

| command | params | 说明 |
|---|---|---|
| `emotion` | `name`: `happy` / `shy` / `angry` / `surprised` / `sad`；`duration`: 秒，默认 3 | 播放预设表情 |
| `lip_sync` | `weight`: 0–100 | 设置口型权重 |
| `audio_peak` | `peak`: 0.0–1.0（超出会夹到 0–1） | 上报音频峰值 |

示例：

```json
{"command":"emotion","params":{"name":"happy","duration":3}}
{"command":"lip_sync","params":{"weight":60}}
{"command":"audio_peak","params":{"peak":0.42}}
```

模型未加载时，依赖模型状态的指令会失败并输出警告。

## 六、Python 示例

```python
import json
import os
import socket

plugin_dir = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(plugin_dir, "config.json"), "r", encoding="utf-8") as f:
    config = json.load(f)

sock = socket.create_connection(("127.0.0.1", 8799), timeout=5)
sock.sendall((str(config["key"]).strip() + "\n").encode("utf-8"))

def send(command, params=None):
    payload = {"command": command, "params": params or {}}
    sock.sendall((json.dumps(payload, ensure_ascii=False) + "\n").encode("utf-8"))

send("emotion", {"name": "happy", "duration": 3})
send("lip_sync", {"weight": 50})
```

## 七、调试与常见问题

| 现象 | 排查方向 |
|---|---|
| 菜单里没有插件按钮 | 缺少 `config.json`、`id`/`launchPath` 为空、`launchPath` 文件不存在，或文件夹名与 `id` 不一致 |
| 插件启动后连不上 | 主程序未启动、端口 8799 被占用，或目标程序启动失败 |
| 连接被立即断开 | 第一行不是裸 key、key 与主程序不一致，或 5 秒内没有发送 key |
| 指令没反应 | 当前模型没有表情控制器、字段名写错、`command` 拼写错误，或未加载模型 |

## 八、安全与限制

- 服务器只绑定 `127.0.0.1`，不暴露到局域网
- key 是本地共享口令，不是加密；不要运行来源不明的插件
- 插件进程以当前用户权限运行，拥有与本软件相同的文件访问能力
- 插件产生的版权、合规与安全问题由插件作者与使用者自行承担

## 九、协议与分发

主程序**不内置任何插件**。插件以独立文件夹形式单独分发，放到程序根目录的 `Plugins/` 下即可被识别；主程序目录里不含插件内容。

插件开发协议、示例模板与分发规范计划在独立插件仓库发布。在此之前，本文只作为本地插件接口说明。
