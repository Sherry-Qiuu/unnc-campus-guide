# 理工楼入口细化

本轮依据仓库内 `Source/CampusWeb/assets/photos/pmb.jpg` 补充理工楼（PMB，2 号建筑）的入口立面：五跨通高玻璃、石材竖柱、窗框分格、中央入口横梁和门把手。尺寸来自照片比例估算，未作实地测量；入口朝向依据建筑边界及校园中心自动选择，仍需更多外景确认。

保留原有 34 个建筑平面、地标、道路、水体及植被数据。新增构件分为玻璃、石材、金属三组，新增 3 个绘制批次。通用门廊已由专用入口替换。没有新增可进入室内空间。

- 网页预览：`Source/CampusWeb/index.html`，双击后进入校园。
- 可编辑细节：`Source/CampusWeb/src/photo-refinement.js` 中 `addPmbPhotoEntrance()`。
- Unity 模型：`Assets/Campus/Models/campus.glb`，已重新导出。
- 截图及验收：`Evidence/pmb-refinement/`。

复查：运行 `node Tools/review-pmb-refinement.mjs`，再运行 `python Tools/validate-export.py` 与 `python Tools/validate-pmb-refinement.py`。修改前页面已保存在本目录的 `baseline.html`，可复现前后对比。

Unity 场景和桌面/Quest 安装包尚未重建，现有安装包不会自动获得此变更。导入新 GLB 后，按工程 README 的构建流程重建场景并复查碰撞和头显性能。本次浏览器检查不能替代 Unity 与头显实测。
