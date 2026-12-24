# 0.4.0 全剧情灰盒验收

验收日期：2026-12-17。Unity 2022.3.62f3c1。

- `CampusStoryPrototype.unity` 已生成，包含 Q00—Q60；电脑版及 Android 构建均成功。
- 电脑真实构建自动验收 52 项通过，运行时错误 0，合成拍头接触 7 次。覆盖序章、羽毛球、错误配方、地图证据、举手时机、图层顺序、预算购物、终章错误机位、重拍、装订、自由校园和存档恢复。详见 `story-smoke.json`。
- Android APK 为 0.4.0 / versionCode 4，48,731,621 字节；ARM64、IL2CPP、OpenXR、Quest 2 清单及新增章节场景对象检查通过。
- APK 签名验证通过，v2 为 true；使用项目原有本地开发签名。
- APK SHA256：`d95eea9939f4e12e621a67c98bd08b1d79d323d66af387ce90873a14bdca2143`。
- 原 `CampusWalk.unity` SHA256 与接入前备份一致：`13410AF122A7B5E3C73CC53B6B72C7F43B6ABEBBBDC24001337E0DC3E9D062F5`。
- 已目视检查 `05-guide-bound.png`，结尾中文与按钮正常。

## 验收边界

尚未安装到 Quest 2；双目显示、手柄姿态、实际挥拍、射线点击、舒适度和 72 FPS 未实测。厨房、实验、购物及聚会布置为按钮交互灰盒。照片为文字描述，B2 是指定答案，真实校园视线与照片构图未确认；站位安全检查不等于构图验证。

原剧情场景与旧验收记录保存在 `_work/backups/chapters-v04/`，附备份清单。测试存档在 `_work/tmp/guide-smoke-20261217-225259-984/`；构建与运行日志在 `_work/logs/`。本轮工具产物均保存在 E 盘工作区，未修改原 D 盘模型项目。
