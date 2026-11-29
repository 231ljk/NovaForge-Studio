---
AIGC:
    Label: "1"
    ContentProducer: 001191440300708461136T1XGW3
    ProduceID: 698792bbe4e82ee6ccb56d3c5baba08b_bf5685f9eb8611f1aa8b525400dc9a98
    ReservedCode1: qsqkOJxfVHXi2OiuFmgKORTZqGf9/aFeY8WUQYMMpkUek4fSSTpUNcSVnlA0KRaXydlJ/73bE0s8L85cpeFOJ0/vG1LIVhtOeQpR5ZyPcOj7gl9pXiFMflAlML3HqQrS9ZaY5g/RrKRQS1scpFLtssxW+9EYIh/bW1v4fYKbKPfnNnQyVI3v47miIdI=
    ContentPropagator: 001191440300708461136T1XGW3
    PropagateID: 698792bbe4e82ee6ccb56d3c5baba08b_bf5685f9eb8611f1aa8b525400dc9a98
    ReservedCode2: qsqkOJxfVHXi2OiuFmgKORTZqGf9/aFeY8WUQYMMpkUek4fSSTpUNcSVnlA0KRaXydlJ/73bE0s8L85cpeFOJ0/vG1LIVhtOeQpR5ZyPcOj7gl9pXiFMflAlML3HqQrS9ZaY5g/RrKRQS1scpFLtssxW+9EYIh/bW1v4fYKbKPfnNnQyVI3v47miIdI=
---

# NovaForge 设备助手（浏览器扩展）

面向 NovaForge ESP32 设备的 Chromium 扩展（Manifest V3）：在浏览器里扫描局域网设备、查看运行状态、控制输出引脚，并可用 NovaForge 云账号查看家庭通讯录与 Home Assistant 地址。

## 兼容性

| 浏览器 | 支持情况 | 说明 |
| --- | --- | --- |
| Chrome 88+ | 支持 | 加载已解压的扩展程序 |
| Edge 88+ | 支持 | 同上，内核 Chromium |
| 小米浏览器（桌面版） | 视内核版本 | 需 Chromium 88+ 且开放扩展管理 |
| 小米浏览器（手机版） | 不支持 | 手机端浏览器不支持安装扩展 |
| Firefox | 不支持 | 未提供 MV2/MV3 适配 |

## 功能

1. 扫描网段（默认 192.168.1.1-254，可改前缀），自动识别 NovaForge 设备的 `/api/state`。
2. 查看设备状态（原始 JSON），一键刷新。
3. 控制输出：填写引脚号与电平，可保存该设备的控制令牌。
4. 云账号：使用 NovaForge 邮箱账号登录，拉取家庭通讯录（家庭名 + HA 地址）。
5. 快捷入口：官网下载页、HA 集成说明、控制台。

## 安装

### Chrome / Edge

1. 打开 `chrome://extensions`（Edge 为 `edge://extensions`）。
2. 右上角开启「开发者模式」。
3. 点「加载已解压的扩展程序」，选择本目录 `browser-extension`。
4. 工具栏出现 NovaForge 图标，点击即打开面板。

### 小米浏览器

仅当浏览器内核为 Chromium 88+ 且提供扩展管理入口时才可尝试：在扩展管理中「加载本地/已解压扩展」，选中本目录。若找不到入口，说明该版本不支持扩展，请改用 Chrome / Edge。

## 目录结构

```
browser-extension/
├── manifest.json   扩展清单（MV3）
├── popup.html      弹窗结构（设备 / 账号 / 快捷 三页签）
├── popup.css       弹窗样式
└── popup.js        逻辑：扫描、探测、控制、云端登录
```

## 使用

1. 让 ESP32 与电脑连同一 Wi-Fi，记下电脑所在网段（如 192.168.1.x）。
2. 打开面板「设备」页签，确认前缀后点「扫描」，等进度跑完。
3. 列表出现设备后点选，右侧显示 `设备地址`；「状态」查看 JSON，「控制引脚」填写引脚号（如 2）与电平（0/1），发送。
4. 如需鉴权，在「控制令牌」填设备令牌，扩展会按 IP 保存到本机，下次自动带出。
5. 「账号」页签填写 NovaForge 邮箱与密码登录，登录后展示家庭通讯录，可直接打开对应 HA 地址。

## 云端契约

- 端点：`https://very-squid-d5gwcdki10d56d962-1454056908.ap-shanghai.app.tcloudbase.com/login`
- 登录：`{action:"email-login", email, password}`，返回 `data.account.{token,tokenTs}`
- 家庭列表：`{action:"homes", email, token, tokenTs}`，返回 `data.homes[{haUrl,haName,provider,lastUsedAt}]`

扩展仅持久化 `email / token / tokenTs`，不保存密码；密码只用于当次登录请求。

## 权限说明

| 权限 | 用途 |
| --- | --- |
| `storage` | 保存登录令牌、扫描前缀、设备令牌 |
| `host_permissions: http://*/*` | 扫描并访问局域网设备 `http://ip/api/*` |
| `host_permissions: https://*/*` | 调用云函数登录与家庭列表 |

## 故障排查

- 扫不到设备：确认同一 Wi-Fi、路由器未开启 AP 隔离；把前缀改成实际网段（如 192.168.31）；手机热点场景为 192.168.43。
- 能扫到但控制失败：设备侧 `/api/set` 可能需要令牌，核对「控制令牌」；或在设备串口日志确认接口路径。
- 登录失败：确认账号已在 HA 集成里注册过；返回 `NO_IDENTITY` 表示会话失效，重新登录即可。
- 家庭列表为空：先在 Home Assistant 的 NovaForge 集成里登录同一账号并启动一次，地址会自动登记到云端。

## 版本

- 1.0.0：首版，设备扫描 / 状态 / 引脚控制 / 云账号家庭列表 / 快捷入口。
*（内容由AI生成，仅供参考）*
