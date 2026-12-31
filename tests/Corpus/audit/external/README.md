# 库外评测

从仓库根目录运行。需要 Linux、Python 3.11+、Git、curl、unzip，ABC 另需 7z。
先核实数据集条款与使用场景。脚本仅按指定来源拉取，新目录必须位于仓库外。
归档模式可在最后追加一个已获授权的本地归档路径。归档和解压目录都会保留。
报告 `coverage.json` 记录文件 SHA-256、声明、缺口和失败，按文件计数，不去重。
这些是独立的静态审计，不会自动写入清单，也不算 .NET 通过。

```bash
ext=tests/Corpus/audit/external
"$ext/run.sh" mfcad /tmp/step-mfcad
"$ext/run.sh" steptools /tmp/step-tools
"$ext/run.sh" abc /tmp/step-abc
"$ext/run.sh" fusion /tmp/step-fusion
# 本地归档例
"$ext/run.sh" fusion /tmp/step-local /path/to/s2.0.1_extended_step.zip
# 已解压的授权样本
python3 tests/Corpus/audit/audit.py --external /path/to/models --out /tmp/ext.json
```

- [MFCAD](https://github.com/hducg/MFCAD/tree/ef6d58a40164d5192666821ce98d0cc90e379fac) 使用 [MIT](../../data/MFCAD-LICENSE.txt)。锁定 commit 和本次 ZIP 的 SHA-256，若 GitHub 重新打包导致摘要改变，脚本会停止。本次从 codeload 下载并提取 15,488 个 STEP，全部为 AP214，覆盖 40/915、10 个部件名称和 5 种组合。16 个代表样本进库。
- [STEP Tools 样本](https://www.steptools.com/docs/stpfiles/ap203e2/index.html) 用于非商业信息性评测。[网站声明](https://www.steptools.com/copyright.html) 对用途有限制，且样本来自不同机构。三个索引列出的 85 份文件按 [SHA-256](steptools.sha256) 校验。实测 54 个 AP203e1、3 个 AP203e2、27 个 AP214，分别命中 128、73、200 个 ENTITY。另一个 snet.stp 同时声明 Boeing 和 AP203，计入 errors，审计退出 1。AP203e2 目录有 7 个实际声明 AP214。相对 `9511de5` 额外命中 AP203e1 41 个实体、13 个组合，AP214 50 个实体、11 个组合，AP203e2 无新增。初选 15 个，跨源去重后保留 13 个，最终集合仍覆盖全部新增项。使用时须随附[原版权声明](../../data/STEPTools-NOTICE.txt)。
- [ABC](https://deep-geometry.github.io/abc-dataset/#license) 保留各模型作者权利，指向 Onshape 条款。脚本取 [STEP v00](https://deep-geometry.github.io/abc-dataset/data/step_v00.txt) 的 0000 分片（约 1.59 GB），按[作者清单](https://deep-geometry.github.io/abc-dataset/data/md5.yml)检查传输完整性。NYU 端点 HEAD 和 Range GET 均为 503，返回维护页。另测 [truck 资源](https://github.com/ricosjp/resources4truck/tree/9bf9de1426c5fc2f2b8d63f501dca0d3c53ebd91/step) 中的四个 ABC 文件，没有独立增益。
- [Fusion 360 Gallery](https://github.com/AutodeskAILab/Fusion360GalleryDataset) 的 [Dataset License](https://github.com/AutodeskAILab/Fusion360GalleryDataset/blob/master/LICENSE.md) 有非商业研究和再分发条件。脚本使用官方 Segmentation Extended STEP s2.0.1。S3 的 HEAD 和 Range GET 均为 403。Hugging Face 的 AI4Manufacturing 分片需登录授权。单测官方仓库 tools/testdata/Couch.step，没有独立增益。两套大包本轮均未下载。
- [DeepCAD](https://github.com/rundiwu/DeepCAD#data) 的 [MIT](https://github.com/rundiwu/DeepCAD/blob/master/LICENSE) 对应项目代码，数据是来自 Onshape 的建模序列。按项目说明生成的 STEP 可用上面的目录命令另测，须标记为派生数据。未将序列当作原始 STEP。
- [CAx-IF 38J](https://www.mbx-if.org/home/wp-content/uploads/2024/06/test_suite_38j_v1.pdf) 介绍公开文件库计划。旧入口本次返回访问检查或跳转到链接页。本轮另从 occt-import-js 获取 Theorem 的 AS1、IO1、S1 等 AP203e2 文件。其他轮次取得授权后可直接审计解压目录。
