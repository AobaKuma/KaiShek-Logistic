# 復仇者模塊

> 狀態：六個模塊已實作（2026-12-24）；只剩 30mm 鏈砲。數值見 `1.7/Exosuit/Defs/ROCA_AvengerModules.xml`。
> 來源：Google 文件「模組更新計畫-十二月」的「凱申物流」一節；`D:/Software/Mega/邊緣世界/失能機關/Avenger_Module.kra`。

## 1. 範圍

機體（`1.7/Exosuit/Defs/ROCA_Avenger.xml`）已經實作。

| 模塊 | 文件指定 | Krita 有圖 |
|---|---|---|
| 防空系統（占兩側） | 8 發刺針、.50 航向機槍的掃射技能；有短征用短征刺針，沒有則用不可改的獨立彈體 | 有 |
| 裝載臂（占兩側） | 二線後勤裝載 | 有 |
| 標槍發射器 | 只有名稱 | 有 |
| 機炮（右肩，T82 20mm） | 對輕裝甲、壓制步兵；武器模塊 | 無，照畫稿風格另畫 |
| 火箭炮（左肩） | 最多 7 枚航空火箭彈，遠程火力壓制 | 無，另畫 |
| 榴彈機槍（右肩） | 只有名稱 | 無，另畫 |
| 鏈砲（右肩，30mm） | 對重裝甲 | 無 |

除鏈砲外都已實作。

## 2. 決定（文件沒有指定的部分）

| 項目 | 做法 |
|---|---|
| 槽位 | 防空系統與裝載臂占 `MountLeft`＋`MountRight`，標槍與火箭炮占 `MountLeft`，榴彈機槍與機炮占 `MountRight`，左右可以各裝一個。都不占手臂，可與武器架並用 |
| 標槍 | 2 發：南面圖有兩個發射口 |
| 裝載臂 | 搬運量 +300、建造速度 +25% |
| 火箭炮 | 一次下令連射到打空（最多 7 枚），散布 4.9 格、射程 54.9。每枚用一支 66 火箭彈（`ROCA_M72Rocket`）裝填 |
| 榴彈機槍 | 框架的肩掛自動砲塔：自行索敵，駕駛員可同時用別的武器；也能指定目標或停火。12 格彈藥，每次連射（4 發）用一格，一格一發高爆砲彈 |
| 機炮 | 武器模塊：`ROCA_Gun_T82` 可拿到手上或放回機體，不能掉落、買賣。20 格彈藥，每次連射（原版 8 發、CE 10 發）用一格，一格兩個鈾 |
| 研究 | 防空系統、裝載臂、火箭炮、榴彈機槍：重型外骨骼＋`ROCA_Research_B`；標槍、機炮：重型外骨骼＋`ROCA_Research_C` |
| 新造的模塊 | 沒有彈藥，要另外裝填（駕駛員自己裝，或在龍門架上由殖民者裝） |

## 3. 貼圖

- 防空系統、裝載臂、標槍：`Source/Art/avenger_modules.py` 從畫稿的圖層產生，用法寫在檔案開頭。
- 火箭炮、榴彈機槍、機炮：在 Krita 執行 `Source/Art/krita_common.py`＋`krita_avenger_modules.py`（第二次呼叫 `flush()`），再執行 `python Source/Art/avenger_icons.py`。來源檔是 `Source/Art/Krita/Avenger_*.kra` 與 `Gun_T82.kra`。

- 畫布每格 768 px，機體貼圖是中央的 512 px。框架會把 `drawSize` 再乘上人形網格的 1.5：機體 `drawSize` 1.6 = 2.4 格寬，模塊整格輸出、`drawSize` 2.4（= 3.6 格）就會對齊。`offset` 是實際格數，以 213.3 px／格換算。
- 駕駛員夾在兩層機體之間：`Avenger`（圖層 -5，座艙內裝）與 `Avenger_Front`（82，背面 95，窗口挖空）。改過 `Avenger_*.png` 要重跑 `python Source/Art/avenger_cockpit.py`。
- 模塊的圖層：機體前 86（背面 97）、機體後 -9；武器再高一層。手持武器是原版的 90（背面 -10）。
- 駕駛員的頭與身體由 `ROCALogistic.PilotOffsetExt`（`ROCA_Avenger.xml`）移到窗口位置；框架的 `headData` 只能移頭。
- 占兩側的模塊側面分成 `_Near`（機體前）與 `_Far`（機體後）兩個節點。單側模塊改用四張圖（含 `_west`），以圖層決定在機體前或後。
- 畫稿的南、北面只畫一支裝載臂，另一支由鏡射產生。
- 模塊沿用框架的上色節點，整張染成單一顏色，不用遮罩。模塊固定出廠為陸軍綠，機體則是陸軍綠或土褐擇一；玩家可在維護艙逐一改色。
- T82 與榴彈機槍的槍身不染色，畫法比照作者的機甲手持武器：中性灰分段平塗、鏤空處純黑、黑邊 7–8 px（512 畫布）、少量黃銅色。
- 榴彈機槍的槍身是俯視圖，因為砲塔會 360 度旋轉。

## 4. 程式與相容

- .50 機槍是技能（FFF 的 `Verb_CastAbilityArcSprayProjectile`，CE 用 `FortifiedCE` 版），不能放進 `verbs`，否則每次射擊都會扣一枚飛彈。CE 下不耗 .50 彈藥，只受冷卻限制。
- `CompManPortableSAM.WornBy` 只回傳第一個發射具；`Patch_PortableLauncherChoice` 讓能防空的那個優先，避免駕駛員另外背著標槍時取錯。
- 原版的 `Verb_LaunchProjectile` 不看 `burstShotCount`，也不更新穿戴武器的連射。火箭炮用 `ROCALogistic.Verb_LaunchProjectileBurst`＋`CompApparelBurst`（需要 `tickerType` Normal）。
- CE 的 `Bullet_70mmAPKWS_HEAT` 是曲射彈，火箭炮改用直射的 `ROCA_Bullet_AerialRocket_CE`。
- 榴彈機槍與機炮的彈藥是 `ROCAExosuit.CompModuleAmmo`（原版的裝填元件，但不提供動詞）。扣彈在動詞裡，連射第一發扣一格：原版在 `ROCA.Exosuit.dll`，CE 在 `ROCA.Exosuit.CE.dll`。框架型別只能出現在這兩個組件，`ROCA.dll` 不可引用。
- CE 的裝填物與原版相同，不用 CE 的彈匣與彈藥背包；投射物仍是 CE 的 40x53mm 與 20x102mm。
- CE 的 `ROCA_M72Rocket` 照 CE 的 M72 LAW（`CE_DisposableRocketLauncher`）：可堆疊 25、射完即棄、一次做五支或一支。
- 已知限制：從機體拆下防空系統時，彈數會保留，但 DMSE 自訂過的刺針會變回預設構型。要保留得實作 `Exosuit.IModuleDataTransfer`，並另建只在 `1.7/Exosuit` 載入的組件。

- 框架的 CE 砲塔不套用連射後的冷卻，所以榴彈機槍在 CE 下把間隔放進預熱時間。

## 5. 補給

- 六個模塊都在裝甲連的補給清單（`1.7/Exosuit/Defs/ROCA_DMC_UnitType_Armor.xml`），合作等級 5 開放，共用「肩部模塊」配額：人數 × 0.1，2～4 個。
