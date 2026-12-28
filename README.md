# MajdataPlayAlpha

## 这个 fork

在 Jian04 的 [MajdataPlayAlpha](https://github.com/Jian04/MajdataPlayAlpha) 上接着改的。

### Mac 版

支持 Apple Silicon。需要 Unity 6 和 Mac 平台组件，运行 `MacOS/build.sh`。

### 新功能

- 平板横屏竖屏都能铺满，横屏时信息栏在右边，可以收起来
- 暂停按钮。继续时倒回一点再开始，暂停过的成绩单独存，带 `*`
- 判定松紧：街机、触屏优化、宽松、自定义
- 星星缩入动画：划过的箭头缩着淡掉，在显示设定里开，默认关

iPad 版用 `iOS/build.sh` 编，出来的 ipa 没有签名，要自己签。iPad 上实际玩过，iPhone 没试过。

## 原版说明

基于 [TeamMajdata/MajdataPlay 2.1.5](https://github.com/TeamMajdata/MajdataPlay/commit/d2189b0ee67413db09ff0cf4e451f984aed538d6)，支持 MajdataViewAlpha 0.6.0 至 0.6.2 谱面语法。程序版本为 **0.6.2 (2.1.5)**，沿用 MajPlay 的输入、判定与计分。

支持 SV / HS、BOUNCE、SPAWN / DESTROY、COLOR / COLORV、SIZE / SIZEV、ALPHA / ALPHAV、ANGLE / ANGLEV、FAKE、图片与轨迹继承、D 区、TouchSlide / P/Q / rp/rq、字幕、显示指令、噪域和滤镜。支持数值与 RGB 渐变；TEXT 支持颜色和 Fonts 内的字体路径。读取 `media_timeline.json` 的音视频剪辑。

噪域的预警、粒子、折射、合并和缩回与 ViewAlpha 对齐。SV / HS 默认包含 blockarea，COLOR / SIZE / ALPHA 默认不包含；零时长仅显示预警。继承载体和 FAKE 不进入判定物量与分数。

音符槽以英文逗号结束。未知或不支持的语法发出警告，跳过对应内容。Play 保留自带判定线，支持开关、染色和拓展；不切换 View 的判定线皮肤，不处理外圈亮度。中央显示对应 Play 已有模式。

设置“判定松紧”决定怎样算按到：街机沿用 MajPlay 的判定；触屏优化只放大触摸范围，时间和街机一样严，是手机和平板的默认值；宽松再放宽星星和 Hold，数值参照 AstroDX 2.2.0；自定义可逐项调整。触屏优化里只有正在划星星的手指才用放大的星星范围，宽松里所有手指都算。触屏优化的成绩和街机算在一起，宽松单独保存；自定义只改范围时和街机算在一起，改了时间就单独保存。只有街机的成绩会上传。数值和出处在 `JudgeProfiles.cs`。

默认 Deluxe，附带皮肤包中的四套皮肤；缺少的 Mine 素材使用 MajPlay 原生素材。Windows 使用 Unity 构建。

## Contribute

- [TeamMajdata/MajdataPlay](https://github.com/TeamMajdata/MajdataPlay)：原生播放器、Mine / SlideCode、输入、判定与计分。
- [MajdataViewAlpha](https://github.com/Jian04/MajdataViewAlpha)：Alpha 语法、轨迹与显示算法。
- [Phira-Pro](https://github.com/Phira-Pro/Phira-Pro)：噪域合成算法和参考素材。
- [AquaMai](https://github.com/MuNET-OSS/AquaMai)：星星缩入动画的效果，代码另写。

遵循 GPL-3.0，保留上游授权与素材来源。

## 构建

使用 Unity 6000.3.17f1，按上游指南初始化子模块并构建。

[上游构建文档](https://docs.majdata.net/en/majdataplay/development/build)
