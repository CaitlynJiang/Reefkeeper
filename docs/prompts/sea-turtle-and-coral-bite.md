# 任务：玳瑁海龟（建模 + 动画）与珊瑚被啃效果

## 背景

Reefkeeper 是一款 PICO VR 海底种珊瑚游戏，用 Unity 6、URP 17 和 XR Interaction Toolkit 3 开发。核心循环是：
种植珊瑚 → 珊瑚吸引生物 → 拍照收集图鉴 → 获得奖励。

海龟是**顶层奖励访客**。玩家种下它爱吃的诱饵珊瑚后，它会游来啃食。被啃的珊瑚会掉一块碎片，玩家可以捡起来再种。
"海龟正在啃珊瑚"是玩家最想拍到的画面，所以啃食必须**好看、可读**，而且让人觉得是正面反馈，不能像珊瑚受了伤害。

本任务**只做美术资产、动画和啃食表现**。海龟的来访 AI、导演系统和图鉴阶段留给后续任务，但要预留好接口。

## 先读这些文件，沿用现有管线

- `Reefkeeper/Assets/Reefkeeper/Editor/CoralGrowth/Blender/coral_crab.py` 和 `Editor/CoralGrowth/CoralCrabBuilder.cs`
  这是现成的生物管线：Blender Python 脚本程序化建模、绑骨、做动画，导出 FBX；再由 Editor builder 生成材质、Animator 和 prefab，并放进测试场景。**海龟请完全照这个模式做。**
- `Scripts/CoralGrowth/CoralGrowth.cs`
  珊瑚用多个阶段子物体（stages）表示生长，已经有 `SetStage` / `Poke` 和弹性挤压动画。
- `Scripts/CoralGrowth/CoralColony.cs` 和 `Shaders/UnderWater/UnderwaterLitCoral.shader`
  珊瑚 shader 的参数由 CoralColony 通过 **MaterialPropertyBlock** 写入。
- `Shaders/UnderWater/UnderwaterLit.shader`、`UnderwaterCoralDebris.shader`、`UnderwaterParticle.shader`
  这是现有的水下光照、碎屑和粒子风格。
- `Scripts/Photos/ReefPhotoTargets.cs` 和 `Scripts/CoralGrowth/CoralCrab.cs`
  这里是可拍摄生物的注册方式。

## 交付物 1：玳瑁海龟模型

- **物种**：玳瑁（hawksbill），体长约 0.8–1.0 m。外形特征要准确：
  - 尖而略带钩的鸟喙状嘴；
  - 背甲是**覆瓦状**、带锯齿后缘的鳞甲，琥珀、褐、金色交错的玳瑁花纹；
  - 前肢是长桨状鳍，各带两枚爪；
  - 头顶有成对的前额鳞。
- **风格**：与项目现有的螃蟹和猫一致，偏卡通、可爱，形体清晰。不要写实到吓人，也不要过度Q版。在 1–3 m 的距离看要有足够细节。
- **性能预算（移动端 VR）**：
  - 3–5k 三角面；
  - 1 个材质、1 张 1024 贴图，花纹可以程序化绘制后烘焙；
  - 骨骼不超过 25 根，包括头、颈、下颌、四肢分节和尾。
- 脚本写到 `Editor/CoralGrowth/Blender/sea_turtle.py`，导出到 `Assets/Reefkeeper/Meshes/SeaTurtle/SeaTurtle.fbx`。

## 交付物 2：动画

每个 clip 都要能循环或衔接自然，而且**根节点不位移**，移动交给脚本控制：

| Clip | 说明 |
|---|---|
| `Swim` | 巡游。前鳍大幅、同步地"飞行式"划水，后鳍控制方向。节奏慢，大约 2–3 秒一个周期 |
| `Glide` | 滑行。前鳍半展开不动，只有微小摆动。可以和 Swim 混合 |
| `Hover` | 悬停或啃食前的定位。前鳍小幅交替拨水 |
| `Bite` | 啃食。颈部前探，张嘴、咬合，再向后一扯，约 1.2 秒。**在咬合那一帧加一个 Animation Event `OnBiteContact`** |
| `Flee` | 受惊快游。划水频率翻倍，身体略微压低 |

- Animator：`Swim ↔ Glide` 用一个参数 `Speed` 做 blend；`Bite` 和 `Flee` 用 trigger 触发。
- 头部转向（看向玩家或珊瑚）**不要做成 clip**。给 head 骨骼留一个可以被脚本 LookAt 的结构，确认在动画上层叠加旋转不会穿帮。

## 交付物 3：珊瑚被啃效果

给 `CoralGrowth` 加一个公开 API：`Bite(Vector3 worldPoint, float radius)`。

一次啃食的效果顺序如下：

1. **形体**：在咬点附近，顶点向内收缩，形成一个"缺口"。这一步在 `UnderwaterLitCoral.shader` 里用 sphere mask 实现，**不要做网格形变或 CPU 修改顶点**。最多同时保留 4 个咬点（float4 数组），超过时覆盖最旧的那个。
2. **颜色**：缺口边缘露出一圈浅色的骨骼质感（米白色），和活体颜色形成对比。这要读起来像"被修剪过"，不要像腐烂。
3. **反馈**：调用现有的 `Poke` 让珊瑚弹性抖一下；在咬点生成一团碎屑粒子，沿用现有碎屑和粒子 shader 的风格，粒子要缓慢飘散；再播一个短促的"咔嚓"音效。如果没有合适的素材，先放一个占位音效，并在汇报里注明。
4. **碎片**：在咬点生成一块可以抓取的珊瑚碎片，复用项目现有的碎片和 pickup 预制体。碎片要有轻微下沉的物理，落到沙地后停下。
5. **再生**：咬痕在可配置的时长内（默认 60 秒）慢慢长回来，也就是 mask 半径渐渐缩为 0。如果珊瑚换了 stage，就清空所有咬点。

⚠️ **注意**：`CoralColony` 已经在用 MaterialPropertyBlock 写这个 shader 的参数。咬点参数必须**和它共存**：先读出已有的值再写回，或者统一用同一个 PropertyBlock 管理，**不能互相覆盖**。改完 shader 后，在没有设置咬点时，渲染结果必须和现在完全一样。

## 交付物 4：Builder 和测试角落

- 新建 `Editor/CoralGrowth/SeaTurtleBuilder.cs`，菜单项按现有编号接下去。它负责生成：
  - 材质（用 UnderwaterLit 系 shader）；
  - AnimatorController；
  - `SeaTurtle.prefab`。
- 在 `TestScene_UnderWater` 里建一个测试角落：一只海龟循环演示 `游入 → Hover → Bite 珊瑚 → Glide 离开`。用一个极简的测试脚本驱动就行，**不需要写正式 AI**。`OnBiteContact` 要真正调用目标珊瑚的 `Bite()`。
- 在 `ReefSpecies` 和照片目标里注册 `SeaTurtle` 物种，让它可以被拍到。至于"啃食中"这个行为标签，只需要留下 TODO 注释即可。

## 验收标准

- [ ] Blender 脚本可以一键重新生成 FBX，Builder 可以一键重建 prefab 和测试角落。
- [ ] 在 1 m、3 m、8 m 三个距离截图，海龟的轮廓都能一眼认出是玳瑁。
- [ ] 啃食过程截图：咬前、咬合瞬间、咬后缺口、碎片落地、60 秒后再生完成。
- [ ] 没有咬点的珊瑚，和改动前的渲染对比无差异，CoralColony 的倾斜和染色依然正常。
- [ ] 测试角落在 PICO 真机或 XR 模拟器里帧率不下降。说明你用了什么方式测量。
- [ ] 进入 Play 模式测试前，先把编辑器 BGM 静音。

## 不要做

- 不写海龟的来访 AI、导演系统、图鉴多阶段，这些是后续任务。
- 不引入新的第三方资产包，也不改动 PXR 或 Quality 项目设置。
- 不提交（commit）。完成后列出改动的文件和截图路径，等我检查。
