# 花卷寄居蟹 Crab_Huajuan.glb

| 文件 | 三角面（含描边） | 内容 |
|---|---|---|
| Crab_Huajuan.glb | 4,856（描边 2,248） | 橙色蟹 + 花卷壳（奶白面团 + 芋紫螺旋卷），5 个动画片段 |
| Crab_Huajuan_coral_old.glb | 4,976 | 上一版（粉色珊瑚团子壳），备份 |

物种：花卷寄居蟹 *Paguroides huajuanus*（游戏内虚构，设定见 `../SPECIES.md`）。
身体来自 `crabs.blend` 的 Crab_Puff；背上的粉色珊瑚团子换成了花卷壳：5 个螺旋卷（共用一个网格）+ 面团芯，照用户给的花卷照片。

单位米，Y 轴朝上（glTF 标准），蟹面朝 **+Z**。根节点 `Crab_Huajuan` 在地面中心。
根节点 extras：`species`、`species_latin`、`tris`、`clips`。

## 描边
每个部件的描边外壳是单独的子节点 `*_Outline`（反向外壳，单面，背面剔除）。
**在 Unity 里把所有 `*_Outline` 的 Cast Shadows 关掉**，否则整只蟹会被描边外壳的阴影压黑。

## 结构（分件 + 空节点枢轴，不是骨骼蒙皮）
- `CrH_BodyRig`：身体，下面挂所有部件
  - `CrH_ShellRig`：背上的花卷壳（`CrH_Coil0`–`CrH_Coil4` 螺旋卷 + `CrH_BunCore` 面团芯）
  - `CrH_EyeRig±1`：眼柄根部，转动 = 看向
    - `CrH_StalkStretch±1`：眼柄伸缩（Z 缩放）
    - `CrH_EyeTop±1`：眼球（Z 位移跟随眼柄，Z 缩放 = 眨眼）
  - `CrH_ClawPivot±1` → `CrH_PinchPivot±1`：钳子 / 钳指开合（+1 是大的脑珊瑚钳）
  - `CrH_Leg{L,R}{0,1,2}_Pivot`：6 条腿

## 动画片段（30 fps）
每个片段都给全部枢轴打了关键帧，切换片段不会残留上一个姿势。

| 片段 | 帧 | 时长 | 类型 | 内容 |
|---|---|---|---|---|
| `Hide` | 1–61 | 2.0 s | 循环 | 蹲在石头后，眼柄缩起，大钳子捂脸，呼吸 |
| `Peek` | 1–76 | 2.5 s | 单次 | 眼柄慢慢升起，中途缩一下，最后像潜望镜一样伸高（结尾 = LookAround 首帧） |
| `LookAround` | 1–91 | 3.0 s | 循环 | 左看右看，眨眼，钳指紧张地夹一下 |
| `Startle` | 1–19 | 0.6 s | 单次 | 眼睛一缩，跳一下，站起来（结尾 = Scurry 首帧） |
| `Scurry` | 1–17 | 0.53 s | 循环 | 碎步横着跑，原地循环；**位移由 Unity 推，方向为本地 +X** |

建议状态机：`Hide`（循环）→ 玩家靠近 → `Peek` → `LookAround`（循环几次）→ 玩家再靠近或盯着看 → `Startle` → `Scurry`（循环，同时沿 +X 移动根节点，约 3 m/s）→ 到新石头后回到 `Hide`。
石头不在这个 glb 里，用场景里的石头；石头高度约 0.8 m 时，`Hide` 只露出花卷壳，`LookAround` 眼睛刚好露出石头。

## 材质
toon 材质转成 PBR 平涂（粗糙度 1，无高光）；渐变和脑珊瑚纹已烘成贴图（打包在 glb 内）。

## 重新生成
```
blender.exe -b ..\crabs.blend --python anim_huajuan.py      # 转轴 + 片段 -> huajuan_anim.blend
blender.exe -b huajuan_anim.blend --python export_huajuan.py  # -> glb/Crab_Huajuan.glb
blender.exe -b --factory-startup --python verify_glb.py -- glb\Crab_Huajuan.glb renders\glb_check.png
```
