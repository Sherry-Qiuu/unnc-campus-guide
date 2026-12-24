# UNNC Campus Walk — Quest 2 独立版

本工程把现有 Three.js 校园迁移到 Unity，并制作面向 Quest 2 独立运行的校园游戏。当前 **0.4.0 全剧情灰盒原型**已接通序章、羽毛球、厨房、课堂、叠图实验、购物、终章装订和自由校园。羽毛球使用拍头接触判定，后续章节主要使用按钮与文字证据，双手拿取器材尚待制作。

## 先玩首段原型

| 入口 | 路径 |
|---|---|
| Unity 原型场景 | `Assets/Campus/Scenes/CampusStoryPrototype.unity`，打开后点击 Play |
| 电脑启动 | 从工程根目录运行 `./Tools/start-guide.ps1`，日志和临时目录定向到工程内 |
| 电脑程序 | `Builds/StoryPrototype/Desktop/UNNC-Guide-Preview.exe` |
| Quest 2 APK | `Builds/StoryPrototype/Android/UNNC-Guide-Quest2.apk` |
| 玩法、保存和构建说明 | [首段原型体验说明](Evidence/first-loop/体验说明.md) |

电脑用 **G 打开指南、E 就近互动、F 请阿岚发球、空格挥拍**。Quest 2 用右手 A 就近互动、右手挥拍、左手侧键托球，松开后发球；左手扳机可请阿岚发球。

已在电脑构建中通过 52 项自动检查，包括整条故事线、错误分支、装订及通关存档重载。旧合照与新合照暂为文字证据页，角色与活动场地为原型表现；B2 机位是灰盒规则，真实构图未验收。头显追踪、实际挥拍、舒适度和帧率仍需 Quest 2 实机验收。

**0.2.0 照片细化**：已按用户核对的照片重做钟楼部分立面、两侧入口与塔顶细节，并细化 IEB（地图 30 号）幕墙与竖向构件。查看 [修改前后交互对照](Evidence/photo-refinement/index.html) 和 [细化记录](Evidence/photo-refinement/说明.md)。可编辑网页建模源码现位于 `Source/CampusWeb`；Unity 场景和 GLB 使用同一轮修改。

## 打开工程

使用本机已安装的 **Unity 2022.3.62f3c1** 打开本目录。体验剧情打开 `Assets/Campus/Scenes/CampusStoryPrototype.unity`；原校园漫游使用 `Assets/Campus/Scenes/CampusWalk.unity`。

项目使用 URP 14.0.12、OpenXR 1.8.2、XR Interaction Toolkit 2.5.4、Input System 1.7.0、glTFast 6.0.1，依赖版本记录在 `Packages/manifest.json` 与 `packages-lock.json`。不要直接升级到当前最新 Meta SDK；它的 Unity 版本要求与本项目不同。

电脑预览位于 `Builds/Desktop/UNNC-Campus-Preview.exe`；头显安装包位于 `Builds/Android/UNNC-Campus-Quest2.apk`。以 `Evidence` 中构建记录与文件实际存在为准。

## 操作

| 场景 | 操作 |
|---|---|
| Quest 2 | 右摇杆向前推住瞄准地面，松开传送；绿色表示允许落点 |
| Quest 2 | 右摇杆左右：30° 步进转向 |
| Quest 2 | 左 X：地图；左 Y：菜单 |
| Quest 2 | 菜单中用右控制器射线和扳机选择按钮 |
| 平滑移动 | 菜单中开启后，使用左摇杆；初始默认关闭 |
| 电脑 | WASD 移动，按住鼠标右键转向；鼠标中键尝试传送 |
| 电脑 | M：地图；Esc：菜单；R：返回一号门 |
| Unity 编辑器 | F2：切换 XR Device Simulator；按其标准键位模拟头显与控制器 |

控制器模型为轻量代理，不是精细 Touch 外观。当前不启用裸手追踪。键鼠预览与 XR 模拟器只能验证逻辑，不能替代 Quest 2 的追踪、延迟或舒适度测试。

## 资产与可编辑性

- `Assets/Campus/Models/campus.glb` 保存完整场景及建筑/区域分组，可导入 Blender 精修；不要求把 HTML 改后缀。
- 原始导出包含 34 块建筑轮廓、30 个校准地标与约 39.6 万三角面；本轮照片细化后约 40.0 万三角面（两者均不含另生成的地面和水面）。
- Unity 生成的材质批次位于 `Assets/Campus/Generated`。近处使用细节网格，远处采用简单体量；行政楼保留钟塔轮廓。
- 植被与物件按空间分组，使用距离显示，避免全校零散物件同时绘制。碰撞不随远景渲染关闭。
- 网页的自定义水面、天空与地面着色器没有原样复制。水面改为低成本几何与材质，地面采用烘焙底图。
- 原项目东侧有建筑超出地面裁剪范围；新增中性边缘地面承托这些建筑，没有移动建筑位置。超出原底图的边缘并非实测铺装。
- Three.js 与 Unity 的手性转换由 glTF 导入处理。元数据按 `Unity X = -Three.js X`、`Unity Z = Three.js Z` 对齐，不额外镜像整个模型。

## 校园模型与漫游构建

所有命令从工程根目录执行。运行 Unity 的封装脚本将临时文件、包缓存、Gradle 缓存和日志定向到工程 `_work` 内。

本节命令构建 `CampusWalk.unity`。剧情原型请使用体验说明中的 `CampusGuideBuilder` 命令。

```powershell
# 已有模型时生成场景；会重新创建生成资产和场景，不应覆盖手工精修后的场景。
./Tools/run-unity.ps1 -LogName configure

# 烘焙轻量静态光照，并构建电脑预览。
./Tools/run-unity.ps1 -Method Campus.Editor.CampusProjectBuilder.BakeAndBuildDesktop -LogName desktop -Graphics

# 构建独立 APK；需要先准备本地开发签名文件。
./Tools/run-unity.ps1 -Method Campus.Editor.CampusProjectBuilder.BuildAndroid -LogName android -BuildTarget Android

# 检查 GLB 完整性。
python Tools/validate-export.py

# 运行电脑版自动检查，并检查输出画面不是空白。
./Tools/test-preview.ps1
python Tools/validate-preview.py

# 核对 APK 的 ARM64、IL2CPP、OpenXR 与 Quest 清单配置。
python Tools/validate-apk.py
```

重新迁移网页模型时：

```powershell
node Tools/export-campus.mjs '<现有 HTML 校园项目目录>'
```

导出脚本使用项目内 Three.js r157 导出器，临时浏览器 profile 位于 `_work/tmp/export/edge-profile`，导出结束会删除。桥梁元数据来自相同导出坐标系；修改原路线数据后应同步更新 `Assets/Campus/Data/bridges.json`。

## 安装到 Quest 2

1. 通过 Meta 官方开发者流程启用设备开发模式。
2. 用 USB 连接电脑，戴上头显确认允许 USB 调试；授权必须由用户完成。
3. 运行 `./Tools/install-quest.ps1`。多设备时传入 `-Serial`，脚本不会自行选择不明确的目标。
4. 戴上 Quest 2 打开应用。如果应用在“未知来源”分类，找到 **The Unfinished Campus Guide**（剧情版）。
5. 拔掉 USB、退出 Link，再次直接从头显中启动。此时应无需电脑渲染或网络串流。

当前签名仅供本地开发安装。签名文件位于 `_work/keys/campus-debug.keystore`，不属于正式商店发布密钥。更换开发机时，保留同一开发密钥才能直接覆盖安装；正式发布另行配置生产签名。

若只复制了工程源码而没有 `_work`，可在工程根目录生成新的本地开发密钥。新密钥不能直接覆盖由旧密钥签名的安装包。

```powershell
New-Item -ItemType Directory -Path _work/keys -Force | Out-Null
& 'D:/Unity/2022.3.62f3c1/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool.exe' -genkeypair -keystore _work/keys/campus-debug.keystore -alias campusdebug -keyalg RSA -keysize 2048 -validity 10000 -storepass android -keypass android -dname 'CN=Campus Development'
```

## 验证记录

`Evidence` 保存导出检查、迁移统计、构建结果和运行检查。头显目前不在手边，因此任何桌面截图与通过结果都不能表述为“Quest 2 实测通过”。

静态光照已生成 1 张光照贴图，60 个主要建筑网格参与烘焙。程序化模型仍有 59 项光照 UV 重叠警告；后续进入 Blender 精修时需要重新展开这些网格的第二套 UV。本轮只对有明确照片依据的部分进行视觉细化，高度和细部尺寸仍为估算。

全校预览图在 `Evidence/unity-campus-overview.png`，运行截图在 `Evidence/desktop-runtime.png`，验收边界见 `Evidence/VALIDATION.md`。

拿到头显后按以下顺序复测：

1. 断开电脑后启动，确认双目显示、头部追踪与左右控制器。
2. 测试 X/Y 菜单、右手射线点击、传送与步进转向。
3. 检查水边、桥、台阶、建筑外墙，确认不穿楼或落水。
4. 检查地图红点与实际位置，中文可读，无缺字或粉色材质。
5. 在行政楼、生活区、图书馆与体育区测试最复杂视角；以稳定 72 FPS 为初始目标。
6. 连续漫游至少 15 分钟，检查温升后的帧率与内存稳定性。
7. 开启头显录屏再测试一次，检查录屏开销；录屏参数以设备上实际可选项为准。

## 第三方内容

Three.js 导出器的 MIT 许可证在 `Tools/Vendor/three-LICENSE.txt`。中文字体由 Google Fonts 的 Noto Sans SC 裁剪，OFL 许可证在 `Assets/Campus/Fonts/OFL.txt`。Unity 包按各自包内许可证使用。建筑与校园故事仍是用户项目内容，模型精度限制见原校园修正说明。

本次未提交 Git。后续将源码纳入版本控制时，建议提交说明为 `feat(vr): add Quest 2 campus prototype`，使用现有 `.gitignore` 排除缓存和构建文件。
