# 验收记录

## 已完成的交付范围

原网页校园已导出为可编辑 GLB，并建立 Unity 2022.3.62f3c1 工程。包含校园漫游、左右控制器代理、传送、步进转向、可选平滑移动、地图、菜单与返回起点。0.2.0 按用户核对的照片细化钟楼和 IEB，具体记录在 `photo-refinement/说明.md`。当前阶段未制作羽毛球、实验、厨房、课堂或购物任务。

## 导出与场景检查

- `export-validation.json`：GLB 自包含，226 张嵌入图像，34 块建筑轮廓、30 个地标、5 座桥的数据齐全。68 个多材质网格均具有独立三角形索引范围。
- `source-provenance.json`：原项目的 HTML、模板和 world.json 哈希未改变。
- `migration-summary.json`：本轮导入的 12,566 个渲染器在合并阶段缩减为 1,306 个；运行记录的 1,310 个包含后续添加的边缘地面等对象。这些数字不能用于推断头显帧率。
- `lighting-bake.txt`：60 个主要建筑网格参与烘焙，生成 1 张光照贴图。仍有 59 项 UV 重叠警告，需要在模型精修时处理。
- `photo-refinement/geometry-validation.json`：建筑轮廓、地标、道路、水岸、校门及树位源数据保持不变。
- `photo-refinement/unity-collision.json`：钟楼中央通道不被建筑碰撞挡住，邻接墙体仍有碰撞。
- `photo-refinement/material-validation.json`：钟楼窗格批次含 476 个立面三角形，不含会覆盖窗格的顶面三角形。

## 电脑运行检查

`desktop-smoke.json` 与 `preview-validation.json` 记录：起点位于可通行区域，起点下方存在地面碰撞，场景包含建筑碰撞，地图与菜单可打开和关闭，30 个地标存在，运行异常计数为 0。

`desktop-runtime.png` 来自实际构建的电脑程序，`unity-campus-overview.png` 来自 Unity 编辑器。图像检查同时验证亮度与颜色数量，并经过人工查看，已排除空白画面。总览拍摄时临时关闭远雾和强制显示建筑细节；运行版保留距离显示、LOD 和远雾。

修复了未连接头显时 XR 姿态覆盖电脑相机的问题，以及构建时裁剪了运行所需 URP 着色器变体的问题。上述检查验证部分逻辑与画面，未自动验证每一条道路、每座桥和所有菜单按钮点击。

## Android 包检查

`android-build.txt` 记录 Unity 构建结果；第二行是 Unity 报告的构建总量，不是 APK 压缩后的文件大小。实际包大小、SHA-256 和原生库检查在 `apk-validation.json`。

验证目标：包名 `edu.unnc.campusguide`，仅 ARM64，包含 IL2CPP、OpenXR 加载器、入口场景和 Quest VR 配置。当前为本地开发签名，适合开发者模式下安装测试。

0.2.0 最终构建成功，APK 为 48,028,149 字节（约 45.8 MiB），versionCode 为 2；清单与原生库检查通过，`apksigner verify --verbose` 确认 APK Signature Scheme v2 签名有效。

## 尚待 Quest 2 实机验收

未连接实际头显，因此未进行安装、双目显示、头部和手柄追踪、射线点击、录屏或性能测试。72 FPS 是目标，不是测得结果；没有可报告的实机 FPS 或舒适度结论。

拿到头显后依照 README 的安装与复测步骤操作，特别检查水边、桥面、台阶、墙体、中文显示、复杂视角和连续运行后的帧率。必须拔掉 USB 并退出 Link 后启动一次，确认独立运行。

## 文件与缓存位置

交付工程、模型、构建、截图和日志均位于本工作区的 `unnc-campus-vr` 内。`_work` 集中保留构建依赖缓存、日志、导出中间文件和开发签名，`Library` 是 Unity 的可再生成缓存，不需要随源码归档。导出浏览器使用的临时 profile 已删除。未主动向 C 盘写入项目产物；Unity 自身的系统服务与授权组件可能维护其原有系统状态，本记录不代表对整台电脑的磁盘审计。
