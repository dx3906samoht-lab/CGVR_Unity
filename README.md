# 岁序金轮：汉诺塔夺宝

> 桌面可运行版 **v0.9**（Unity 6000.7.1f1）｜Windows 64 位｜无需安装 Unity 即可直接游玩

---

## ▶ 怎么打开游戏（最简单）

**双击运行 [`Game/HanoiMvp.exe`](Game/HanoiMvp.exe)** 即可开玩。

- 也可以双击仓库根目录的 **`PLAY_GAME.bat`** 一键启动。
- 想下载到别的电脑：下载根目录的 **`HanoiMvp_Windows_v0.9.zip`**，解压后运行里面的 `HanoiMvp.exe`。
- ⚠️ `HanoiMvp.exe` 必须和同目录的 `HanoiMvp_Data`、`UnityPlayer.dll` 等文件待在一起，不要单独把它们拆开或只复制 exe。

首次启动会编译着色器，可能需要十几秒；窗口默认 1600×900。

### 运行截图

| 开场 UFO | 羊皮纸规则 | 游戏场景 | 破封胜利 |
|---|---|---|---|
| `Game/shots/01_intro_ufo.png` | `Game/shots/01d_parchment.png` | `Game/shots/02_play.png` | `Game/shots/06_win.png` |

---

## 操作方式

| 按键 | 作用 |
|---|---|
| 鼠标左键 | 开场点击羊皮纸上的「**破**」开始；游戏中点击立柱最上方的齿环拿起，移动鼠标到目标柱出现落点光环后再次左键放下 |
| 鼠标右键 | 取消持环，齿环回到原柱（不计违规） |
| `Esc` / 右上「暂停」 | 暂停 / 继续（暂停时计时冻结、手持齿环自动回位） |
| `Enter` / `空格` | 开场跳过动画直达羊皮纸；结算页确认选项或切换难度 |

**规则**：严格汉诺塔——一次只移动一枚、只能拿柱顶齿环、大环不可压小环；把全部齿环按「大下小上」移到瑞羊柱即通关。首次成功拿环开始计时，归零判负并可重来；**无提示功能**。

**难度**：胜利/失败结算页均可直接切换「简单 4 环 / 困难 5 环 / 挑战 6 环 / 极限 7 环」，点选即以新难度开一局。「再玩一次 / 再试一次」沿用当前难度。评级为天工 / 巧手 / 入门（依据违规次数与用时）。

---

## 在 Unity 里打开与重新构建源码

1. 安装 **Unity 6000.7.1f1**（Unity Hub 中安装对应版本即可）。
2. Unity Hub → **Open** / **添加项目** → 选择本仓库根目录（包含 `Assets`、`Packages`、`ProjectSettings` 的那一层）。
3. 等待首次导入完成，打开场景 `Assets/_Project/Scenes/MvpDesktop.unity`，点击 **Play** 即可运行。
4. 编辑器菜单（可选）：
   - `Hanoi MVP > Rebuild Desktop Scene`：重新生成桌面场景；
   - `Hanoi MVP > Build Windows Player`：重新构建 Windows 可执行版。

> 仓库仅包含游戏运行所需的工程文件与构建产物，不含素材候选库、工具链缓存及开发过程文件；`Packages/manifest.json` 仅保留 Unity 官方模块依赖。

---

## 目录结构

```text
├── Game/HanoiMvp.exe          ← 直接双击开玩（完整构建目录）
├── HanoiMvp_Windows_v0.9.zip  ← 一键下载的完整 Windows 包
├── PLAY_GAME.bat              ← 根目录快捷启动脚本
├── Assets/_Project/           ← Unity 游戏源码、场景、着色器与运行资源
│   ├── Scenes/MvpDesktop.unity
│   ├── Scripts/Mvp/           ← 规则、BFS 最短解、主控、程序化网格
│   ├── Editor/                ← 场景重建与打包菜单
│   └── Resources/             ← 模型、贴图、音频（含 _provenance.json 出处信息）
├── Packages/manifest.json
└── ProjectSettings/
```

## 素材出处

游戏内使用的第三方资源均为 CC0 1.0：马首半身像来自 Poly Haven《Horse Head》（作者 Tina），羊首半身像来自 Mint《Ram with Curled Horns》，氛围 BGM《Garg Oilers》与音效取自 CC0 音频包；其余立柱、齿环、锁链、封印与特效均由工程内程序化生成。详细出处与许可见 `Assets/_Project/Resources/` 下各目录的 `_provenance.json`。
