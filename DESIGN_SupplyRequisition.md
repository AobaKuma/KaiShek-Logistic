# 部隊類型與補給申請（Supply Requisition）— 初期規劃

> 狀態：**S0 已完成並通過遊戲內測試**（編制層級、部隊類型、「編制」分頁；2026-12-23）。**S1～S3 已完成**（申請、冷卻、貨櫃空投、「補給申請」分頁、三語言）並通過原版與 CE 的遊戲內測試（`-Only supply`），另加入伍配發（§6.4）。**S4 已完成**（迫砲連與便攜式 81mm 迫砲）並通過原版與 CE 的遊戲內測試（`-Only mortar`）。**配屬排已實作**（§11.4）。**S5 已完成**（防空連、刺針與步兵搜索雷達，`-Only airdefense`）。**S6 已完成**（裝甲連，`-Only armor`，加 `-Exosuit` 測有框架的情況）。**反裝甲連已完成**（拖式、紅隼一型與二型、標槍，§3.8，`-Only antiarmor`）。S7 尚未進行。依現實編制整理的後續候選見 **§11**。
> 範圍：先建立殖民地的**編制層級**與**部隊類型**，再讓玩家經通訊向防禦動員司令部（DMC）申請基本裝備，7～15 天後以貨櫃空降送達。
> 上層設計見 [DESIGN_DefenseMobilizationCommand.md](DESIGN_DefenseMobilizationCommand.md)，貨箱外觀與空投沿用 [DESIGN_LogisticsQuest.md](DESIGN_LogisticsQuest.md)。
> 標示：**[XML]** 純定義、**[C#]** 需程式；**（建議）** 是需求沒有指定、由本文件先填的值；未確認的 API 標 `[UNVERIFIED]`。

## 1. 需求

| 項目 | 規則 |
|---|---|
| 開放條件 | 合作等級 ≥ 2（`ROCA_Coop_2` 編成部隊） |
| 可申請品項 | 由部隊類型決定；初始只有步兵 |
| 步兵品項 | T65、M1 鋼盔、BDU 制服、T3-75 面具袋 |
| 迫砲連 | 便攜式 81mm 步兵迫擊砲 |
| 防空連 | 從 DMSE 複製刺針等內容 |
| 裝甲連 | 復仇者步行框架；部隊升到**旅級**後解鎖 |
| 可申請數量 | 由部隊人數決定 |
| 介面 | 類似交易視窗，逐項調整數量後送出 |
| 頻率 | 每 30 天一次 |
| 送達 | 申請後 7～15 天 |
| 形式 | 與後勤倉儲任務相同的貨櫃，空降抵達 |

## 2. 流程

```
通訊台／通訊背包 → Dialog_DMC「補給申請」分頁
   → 調整各品項數量（上限＝依人數計算的配額）→ 確認
   → 扣用本期申請、開始 30 天冷卻、排定 7～15 天後的送達時間
   → 到期：貨櫃空投到據點，寄出送達信件
   → 殖民者打開（可先整箱搬移）→ 裝備掉落在旁邊
```

- 冷卻從**送出申請時**起算。最長送達時間 15 天小於冷卻 30 天，所以同時最多只有一批在途。
- 沒用完的配額不累積。送出後不可修改或取消（建議）。
- 申請免費，不扣戰功與戰線（建議）。限制來自配額、冷卻與裝備等級。

## 3. 部隊類型

### 3.1 定位

部隊類型是**整個殖民地**的編制，同一時間只有一種，決定能向 DMC 申請哪些裝備。它和 `ROCA_BranchDef` 不同：兵科屬於軍官個人，在任官時選擇，決定支援與加成；部隊類型可以拿兵科當作改編條件。

初版只影響補給申請，不加屬性、不改支援，也不限制玩家自行製造或購買的裝備。

### 3.2 編制層級（建議）

模組目前沒有編制層級，「旅」只出現在玩家派系的隨機名稱裡，需要新增。層級同樣屬於整個殖民地，只升不降。

| 層級 | defName | 合作等級 | 士兵人數 | 最高階軍官 |
|---|---|---|---|---|
| 排級（預設） | `ROCA_Echelon_Platoon` | — | — | — |
| 連級 | `ROCA_Echelon_Company` | 3 | 8 | 中尉 |
| 營級 | `ROCA_Echelon_Battalion` | 4 | 13 | 少校 |
| 旅級 | `ROCA_Echelon_Brigade` | 5 | 20 | 上校 |

- 人數等於該軍階本身的晉升門檻，軍階等於該合作等級的軍官上限，所以每一級都剛好能達成。
- 旅級條件**已定案**（2026-12-23）：合作等級 5、20 名士兵、一名上校。
- 達成條件後在「編制」分頁按升級按鈕，依序升級，不需費用，並寄信通知。
- 條件只在升級當下檢查，之後減員不降級。
- 層級只用來解鎖部隊類型，不改變配額，也不改派系名稱。

### 3.3 類型與改編條件（建議）

| 類型 | defName | 編制層級 | 需有軍官 | 特色 |
|---|---|---|---|---|
| 步兵 | `ROCA_Unit_Infantry` | 排級 | — | 預設；裝備均衡，專用武器少 |
| 偵查連 | `ROCA_Unit_Recon` | 排級，且合作等級 2 | — | 輕裝；等級 2 起配 T57，夜視早於步兵 |
| 火力連 | `ROCA_Unit_Weapons` | 連級 | 少尉以上，兵科為火力連 | 機槍與火箭多，步槍少 |
| 迫砲連 | `ROCA_Unit_Mortar` | 連級 | 少尉以上，兵科為迫砲連 | 便攜式 81mm 迫砲與砲彈 |
| 防空連 | `ROCA_Unit_AirDefense` | 營級 | 上尉以上，兵科不限 | 刺針、飛彈與步兵搜索雷達 |
| 憲兵連 | `ROCA_Unit_MilitaryPolice` | 營級 | 上尉以上，兵科不限 | 治安裝備、手槍、精準步槍 |
| 特勤隊 | `ROCA_Unit_SpecialForces` | 營級，且合作等級 5 | 上尉以上，兵科為步兵連 | 高階裝備；配額較低 |
| 反裝甲連 | `ROCA_Unit_AntiArmor` | 營級 | 中尉以上，火力連兵科 | 拖式飛彈架與飛彈、紅隼；等級 5 加標槍與紅隼二型 |
| 裝甲連 | `ROCA_Unit_Armor` | 旅級 | 上尉以上，兵科不限 | 復仇者步行框架；需要 Exosuit Framework |
| 守備連 | `ROCA_Unit_Guard` | 連級 | 中尉以上，兵科不限 | 配額是步兵的兩倍，但只有舊式裝備 |
| 衛生連 | `ROCA_Unit_Medical` | 連級 | 中尉以上，兵科不限 | 醫藥、睡袋與醫療床 |
| 化學兵連 | `ROCA_Unit_Chemical` | 營級 | 上尉以上，兵科不限 | 面具人人有份；煙幕、燃燒與滅火裝備 |
| 保修連 | `ROCA_Unit_Maintenance` | 旅級 | 上尉以上，兵科不限 | 零件、鋼鐵與機工連身服 |

| 高空勤務中隊 | `ROCA_Unit_AirborneService` | 營級 | —（只能當連級虛編單位） | 呼叫六名涼山特勤隊員 |
| 空運支援中隊 | `ROCA_Unit_Airlift` | 營級 | —（只能當連級虛編單位） | 呼叫待命的聯絡運輸機 |

- 兩個航空中隊設 `supportOnly`：不出現在本隊的改編清單，不配發裝備，也沒有旅名用的 `brigadeTag`。
- 偵查連不設連級與軍官條件：兩者都要合作等級 3 才能取得，設了就無法在等級 2 改編。它也不能配屬。
- 類型不再各自設人數門檻，統一由編制層級決定。憲兵因此從原先提議的 10 人變成 13 人。
- 沒有啟用 Exosuit Framework 時，裝甲連不存在，介面也不顯示；旅級仍可升級。

### 3.4 改編規則（建議）

- 在「編制」分頁申請改編，符合條件即生效，不需費用；確認框列出新舊裝備表的差異。
- 兩次改編至少間隔 60 天。首次由步兵改編不受此限。
- 可以改回步兵，或在符合條件的類型之間轉換。
- 條件只在改編當下檢查。之後軍官陣亡或人數減少，編制保留，但配額會隨人數下降。
- 改編不重置補給冷卻，也不影響已在途的批次。

### 3.5 裝備表（建議）

每個類型由數個**欄位**組成。欄位內的品項共用一份配額，達到合作等級後會多出新選項，舊品項仍可申請。標 **※** 的是要新增的物品（§3.6、§3.7），其餘 defName 現已存在。

**步兵**

| 欄位 | 等級 2 | 等級 3 新增 | 等級 4 新增 | 等級 5 新增 |
|---|---|---|---|---|
| 步槍 | `ROCA_T65AR` | `ROCA_T57R`、`ROCA_T65K2AR` | — | `ROCA_T91AR` |
| 頭盔 | `ROCA_Apparel_M1Helmet` | — | `ROCA_Apparel_Helmet` | — |
| 制服 | `ROCA_Apparel_FieldUniform` | — | — | — |
| 面具 | `ROCA_Apparel_MaskPouch` | — | — | — |
| 背心 | — | `ROCA_Apparel_TacVest` | — | — |
| 專用武器 | — | — | `ROCA_T85GL` | — |
| 夜視 | — | — | — | `ROCA_Apparel_NVGPouch` |

等級 2 只有原需求的四種品項。

**偵查連**（等級 2 起）

| 欄位 | 等級 2 | 等級 3 新增 | 等級 4 新增 | 等級 5 新增 |
|---|---|---|---|---|
| 步槍 | `ROCA_T57R` | `ROCA_T65K2AR` | — | `ROCA_T91AR` |
| 頭盔 | `ROCA_Apparel_M1Helmet` | — | `ROCA_Apparel_Helmet` | — |
| 制服 | `ROCA_Apparel_FieldUniform` | — | — | — |
| 面具 | `ROCA_Apparel_MaskPouch` | — | — | — |
| 背心 | — | `ROCA_Apparel_TacVest` | — | — |
| 夜視 | — | — | `ROCA_Apparel_NVGPouch` | — |
| 專用武器 | — | — | — | `ROCA_T93K1SR` |

步槍配額與步兵相同（人數 × 0.5），頭盔、制服、面具、背心減半（人數 × 0.25）。

**火力連**（等級 3 起）

| 欄位 | 等級 3 | 等級 4 新增 | 等級 5 新增 |
|---|---|---|---|
| 步槍 | `ROCA_T65K2AR` | — | `ROCA_T91AR` |
| 頭盔／制服／面具／背心 | 與同等級步兵相同 | 同左 | — |
| 專用武器 | `ROCA_Turret_T74GPMG`、`ROCA_M72Rocket` | `ROCA_M249SAW` | `ROCA_FNMAG`、`ROCA_Apparel_T91GMG` |

**迫砲連**（等級 3 起）

| 欄位 | 等級 3 | 等級 4 新增 | 等級 5 新增 |
|---|---|---|---|
| 迫砲 | `ROCA_Turret_Mortar81mm` ※ | — | — |
| 砲彈 | `Shell_HighExplosive`、`Shell_Smoke` | `Shell_Incendiary` | — |
| 步槍 | `ROCA_T65K2AR`、`ROCA_T77SMG` | — | `ROCA_T91AR` |
| 頭盔／制服／面具／背心 | 與同等級步兵相同 | 同左 | — |

**防空連**（等級 4 起）

| 欄位 | 等級 4 | 等級 5 新增 |
|---|---|---|
| 發射具 | `FFF_Apparel_StingerLauncher` ※ | — |
| 飛彈 | `FFF_Missile_Stinger` ※ | — |
| 雷達 | `ROCA_InfantrySearchRadar` ※ | — |
| 步槍 | `ROCA_T65K2AR` | `ROCA_T91AR` |
| 頭盔／制服／面具／背心 | 與同等級步兵相同 | — |

**憲兵連**（等級 4 起）

| 欄位 | 等級 4 | 等級 5 新增 |
|---|---|---|
| 步槍 | `ROCA_T91SAR`、`ROCA_T77SMG` | — |
| 手槍 | `ROCA_T75K2HG` | — |
| 頭盔 | `ROCA_Apparel_HelmetPASGT` | `ROCA_Apparel_Helmet` |
| 制服／面具／背心 | `ROCA_Apparel_FieldUniform`、`ROCA_Apparel_MaskPouch`、`ROCA_Apparel_TacVest` | — |
| 護目 | `ROCA_Apparel_RiotGoggles` | — |
| 專用武器 | `ROCA_T85GL` | `ROCA_T93K1SR` |

**特勤隊**（等級 5 起）

| 欄位 | 等級 5 | 等級 6 新增 |
|---|---|---|
| 主武器 | `ROCA_T91AR`、`ROCA_XT68AR`、`ROCA_XT107SMG` | — |
| 頭盔 | `ROCA_Apparel_Helmet` | — |
| 制服／面具 | `ROCA_Apparel_FieldUniform`、`ROCA_Apparel_MaskPouch` | — |
| 背心 | `ROCA_Apparel_ProtectiveVestBlack` | — |
| 夜視 | `ROCA_Apparel_NVGPouch` | — |
| 專用武器 | — | `ROCA_XT98SR` |

**反裝甲連**（營級，等級 4 起）

| 欄位 | 等級 4 | 等級 5 | 每人 | 下限～上限 | 可配屬 |
|---|---|---|---|---|---|
| 發射具 | `ROCA_Apparel_TOW`（架設後為 `ROCA_Turret_TOW`） | `ROCA_Apparel_JavelinLauncher` | 0.05 | 1～2 | 是 |
| 飛彈 | `ROCA_Missile_TOW`（CE：`Ammo_BGM71_HEAT`） | `ROCA_Missile_Javelin` | 0.25 | 2～6 | 是 |
| 專用武器 | `ROCA_Kestrel`、`ROCA_M72Rocket` | `ROCA_KestrelII` | 0.25 | 2～6 | 是 |
| 步槍、鋼盔、制服、面具、背心 | 同防空連 | T91 | | | |

**裝甲連**（旅級，等級 5 起）

| 欄位 | 等級 5 |
|---|---|
| 步行框架 | `ROCA_Module_Avenger` |
| 武器架 | `ROCA_Module_WeaponRack` |
| 肩部模塊 | `ROCA_Module_AvengerAirDefense`、`ROCA_Module_AvengerLoaderArm`、`ROCA_Module_AvengerJavelin`、`ROCA_Module_AvengerRocketPod`、`ROCA_Module_AvengerAutocannon` |
| 專用武器 | `ROCA_FNMAG` |
| 步槍 | `ROCA_T91AR` |
| 頭盔／制服／面具／背心 | 與同等級步兵相同 |

框架發的是物品形態 `ROCA_Module_*`，不是穿戴形態 `ROCA_Apparel_*`。它要在維護龍門架上組裝，龍門架需連接模塊櫃，並需先研究「步行框架」（`WG_HeavyExoskeleton`，要技術藍圖）；玩家沒有這項研究時，領到的框架暫時不能組裝。

框架、武器架與專用武器可由「裝甲排」配屬取得，配額減半。

`ROCA_Apparel_CBRNMask` 只存在於 CE，由 CE 補丁加入特勤的面具欄位。它目前沒有品質（`comps` 不繼承父項，也沒有補回 `CompQuality`），會繞過 §4.3 的捐贈限制，加入前要先補上品質。

**守備連、衛生連、化學兵連、保修連**（2026-12-24 實作，`-Only services`）

全部沿用原版與模組現有的物品和支援程式，沒有新增 C#。每欄為「每人份數，下限～上限」。

| 類型 | 專用欄位 | 其他裝備 |
|---|---|---|
| 守備連（等級 3 起） | 步槍 `ROCA_T65AR`、`ROCA_T57R`（1，4～24）；等級 4 加 `ROCA_Turret_T74GPMG`（0.125，1～3） | M1 鋼盔、BDU、面具（1，4～24） |
| 衛生連（等級 3 起） | 醫藥 `MedicineIndustrial`，等級 4 加 `Penoxycyline`（2，10～40）；病床 `Bedroll`，等級 4 加 `HospitalBed`（0.25，1～6） | 手槍、步槍（0.25，1～6）；鋼盔、BDU、面具（0.5） |
| 化學兵連（等級 4 起） | 面具（1，4～24）；發射器 `Gun_SmokeLauncher`，等級 5 加 `Gun_IncendiaryLauncher`（0.125，1～3）；`Apparel_SmokepopBelt`、`Apparel_FirefoampopPack`（0.25，1～6）；`ROCA_Apparel_HazmatSuit`（0.125，1～3） | 步槍（0.25）；鋼盔、BDU、背心（0.5） |
| 保修連（等級 5 起） | `ComponentIndustrial`（1，5～20）；`ROCA_Apparel_MechanicCoverall`；`Steel`（10，100～300）；等級 6 加 `ComponentSpacer`（0.05，1～2） | 手槍、步槍（0.25）；鋼盔、面具（0.5） |

CE 移除了 `Gun_SmokeLauncher`，所以 CE 下化學兵連改為等級 4 就有燃燒彈發射器、彈藥單多出 `Ammo_30x64mmFuel_Incendiary` 與 `_Foam`、等級 5 加 `ROCA_Apparel_CBRNMask`（沒有品質的品項現在由「司令部配發品不收」擋下，不需先補品質）。

虛編單位的支援（實際冷卻為下列天數乘以 `unitSupportCooldownFactor`）：

| 類型 | 排 | 連 | 營 |
|---|---|---|---|
| 守備 | 守備伍（250 點，8 天） | 守備班（600 點，12 天） | 兩者 |
| 衛生 | 醫藥空投（10 天） | 野戰醫院補給（15 天） | — |
| 化學兵 | 迫砲煙幕、滅火彈（各 3 天） | 大面積煙幕（5 天）、滅火彈 | — |
| 保修 | 零件空投（10 天） | 維修物資（15 天） | — |
| 高空勤務中隊 | — | 涼山特勤隊（15 天） | — |
| 空運支援中隊 | — | 待命運輸機（1.5 天，乘以 2 後為三天） | — |

**高空勤務中隊、空運支援中隊**（2026-12-29 實作，`-Only aviation`）

- 兩者都讓聯絡運輸機降落在玩家指定的那一格。選點時顯示機身虛影，會自動轉到放得下的方向；放不下時在游標旁說明原因。
- 涼山特勤隊：突擊兵 4、狙擊手 1、工兵 1，屬國防動員司令部，司令部敵對時不能呼叫。人數固定，不隨合作等級變動。落地後協同作戰約十小時，再自行走出地圖。
- 待命運輸機：沿用原版「召喚穿梭機」許可的流程。降落後一直等到玩家下令，裝載後選目的地飛一趟，在那裡卸載並返回基地；也可以直接遣返。航程 85 格。
- 原版讓遠行隊接收搭來的穿梭機；聯絡運輸機不屬於玩家，也無法從遠行隊起飛，所以由 `LiaisonTransportArrival.cs` 改成放下人貨後離開。

### 3.6 新裝備：便攜式 81mm 迫砲

模組現有的 81mm 只是場外支援的砲彈，沒有可操作的迫砲，需要新增。FFF 已有可攜帶、可部署的砲塔，不需要新程式。**[XML]**

| 項目 | 做法（數值為建議） |
|---|---|
| 建築 | `ROCA_Turret_Mortar81mm`：1×1、需一人操作；有「拾起」指令（`Fortified.CompMinifyToInventory`） |
| 砲身 | `ROCA_Gun_Mortar81mm`：`isMortar`，用 `CompProperties_ChangeableProjectile` 裝原版迫砲彈 |
| 攜帶形態 | `minifiedDef` 用 `FFF_MinifiedTurret`：放在背包，不佔主武器；徵召後以按鈕部署到相鄰格 |
| 與原版迫砲比較 | 可攜、部署快；最小射程較短、散布較大、耐久較低 |
| 砲管 | 不使用原版的加強砲管耗損，避免野外無法補充 |
| 製作 | `TableMachining`；配方掛在建築上，掛在攜帶形態上只會做出空殼 |
| CE | 砲塔改用 `Building_TurretGunCE`，彈藥組 `AmmoSet_81mmMortarShell`；CE 沿用原版砲彈的 defName，裝備表不必分兩份 |
| 貼圖 | 已完成：座鈑、砲身、攜帶（兼圖示），由 `Source/Art/krita_mortar81.py` 產生 |

可參考 `Dead-Man-Switch/1.7/Defs/Things_Building/DMS_DeployableTurret.xml`。已裝填的砲彈在拾起後會保留（已測）。

實作在 `1.7/Defs/ROCA_Mortar81.xml` 與 `1.7/CombatExtended/Patches/ROCA_Mortar81_CE.xml`。貼圖見 `Source/Art/krita_mortar81.py`。配額：迫砲為人數 × 0.125（1～3 門），砲彈為人數 × 1（6～24 發，各彈種共用）。

CE 會把砲彈歸為可捐贈的彈藥，而砲彈沒有品質，品質限制擋不住。因此沒有品質、又列在任何補給清單上的物品一律拒收捐贈，玩家自製的也一樣。

### 3.7 新裝備：刺針（FFF 共用）與步兵搜索雷達

2026-12-25 起，刺針飛彈與發射具只有一份，放在 FFF 的 Missile 系統（`1.7/Missiles/Defs/Missile/FFF_Stinger.xml`），本模組與 DMSE 共用。舊存檔的 `ROCA_*`、`DMSE_*` 名稱由 `FFF_StingerRenames.xml` 轉換。**不需要依賴 DMSE**。**[XML]**

| 內容 | 位置 |
|---|---|
| 發射具 `FFF_Apparel_StingerLauncher`、飛彈 `FFF_Missile_Stinger`、彈體、部件、投射物、貼圖與翻譯 | FFF `1.7/Missiles` |
| CE 數值（體積、破片、穿甲、命中率） | FFF `1.7/CE/Patches/FFF_Stinger_CE.xml` |
| 本模組的製作條件、不可交易、升空外觀 | `1.7/Patches/ROCA_Stinger.xml` |
| DMSE 的製作條件、買賣、裝配介面、輕型巡飛彈的射擊模式 | DMSE `1.7/Patches/Patch_FFF_Stinger.xml` |
| 步兵搜索雷達 `ROCA_InfantrySearchRadar`（複製自 DMSE） | `1.7/Defs/ROCA_InfantrySearchRadar.xml` 與 `1.7/CombatExtended/Patches/ROCA_InfantrySearchRadar_CE.xml` |

**雷達是必要的。** FFF 只有在地圖上有運作中的我方搜索雷達時，才會攔下敵方空投並交給發射具接戰；沒有雷達時空投照常落地。刺針不靠雷達只能對付末端俯衝的飛彈，而飛彈主要來自 DMSE。因此雷達要和發射具一起配發。它可收進背包，內建電池約可用 18 小時。

實作要點：

- 刺針貼圖在 FFF 的 `1.7/Missiles/Textures/Things/Weapon/FFF_Stinger`，雷達貼圖在本模組的 `Textures/Things/Building/Security/ROCA/Radar_*`（頭部、三腳架、收起的背包與選單圖示，仿刺針小組使用的 PSTAR，由 `Source/Art/krita_radar.py` 產生）；發射具的背負貼圖以 Krita 重畫（`Source/Art/krita_stinger.py`、`Source/Art/Krita/Stinger_Worn_*.kra`），發射特效改用 FFF 的，點火音效改用原版 `Shot_IncendiaryLauncher`。
- 三項都在 `TableMachining` 製作，需 `ROCA_Research_B`（啟用 DMSE 時刺針改依 DMSE 的研究）；都不可交易，也不能捐贈。
- 實測預警時間 640 ticks。射手瞄準 90 ticks、每次發射後冷卻 300 ticks，所以一名射手對同一批空投最多射兩枚。射擊 14 級時每枚命中率約 50%。
- CE 的射擊精度尺度不同（約 2～2.8），FFF 直接相乘會讓命中率變成 100%，所以 FFF 的 CE 補丁把 `maxHitChance` 降為 0.24，DMSE 也一併套用。
- 沒有人員的空投（包括 DMC 的補給貨櫃）不會被攔。
- 發射具在腰帶層，不能與面具攜行袋或通訊背包同時穿戴。
- 只啟用 FFF 時，不會出現 NPC 飛彈陣地事件（已測）。
- **發布順序：** 雷達的內建電池（`CompProperties_BuiltInBattery`）在 2026-12-22 的工作坊版 FFF 還沒有。刺針本體也在新版 FFF。要先發布新版 FFF，再發布本模組與 DMSE，否則會有 XML 紅字，刺針會消失，雷達也只能接電網。
- 與 DMSE 同時啟用時只有一種刺針：材料與研究依 DMSE，機械加工臺也能製作，發射具可另外裝填輕型巡飛彈，並維持不可交易。

### 3.8 新裝備：反裝甲武器

| 武器 | 形式 | 對突擊步行者的反應裝甲 |
|---|---|---|
| 拖式 `ROCA_Turret_TOW` | 收起時是腰帶層的衣服 `ROCA_Apparel_TOW`，徵召後架在相鄰格；直射，一次一枚 | 串聯彈頭，直接擊穿 |
| 標槍 `ROCA_Apparel_JavelinLauncher` | 腰帶層發射具，可重複使用；攻頂、射後不理 | 串聯彈頭，直接擊穿 |
| 紅隼 `ROCA_Kestrel` | 單發，發射後銷毀 | 被擋下，消耗一塊 |
| 紅隼二型 `ROCA_KestrelII` | 同上；較輕（5.1 對 7.6 kg）、較遠、穿甲較高 | 被擋下，消耗一塊 |

- **串聯彈頭**：傷害類型 `ROCA_TandemHEAT` 列在突擊步行者 `CompProperties_DamageBlocker` 的 `excludedDamageDefs`。新增其他有反應裝甲的單位時要一併列入。
- **反應裝甲**：FFF 的 `Comp_DamageBlocker` 只對穿戴的裝甲有效，直接掛在突擊步行者身上時不會觸發。改用 `ROCALogistic.CompReactiveArmor` 後才真正生效：擋下 8 次 20 點以上的傷害，每擋一次自傷 15。
- **漸層**：圓柱面以 `krita_common.py` 的 `shade()` 上漸層，與拖式原稿一致；背負的刺針維持平塗，配合握持圖。選單圖示的底色由 `tow_bake.py` 產生。
- **細節**：窄於 20px 的零件用純色塊；格柵、文字等繁雜處降低對比。刺針天線已用 `calm` 處理，原圖在 `Source/Art/StingerOriginals`。通用畫法收在個人 Skill `rimworld-texture-art`。
- **拖式裝填**：原版砲手只找迫砲彈。槍身的 `ModExtension_TurretAmmo` 指定專用彈藥；飛彈不放進 MortarShells 分類，否則所有迫砲都會裝它。CE 用自己的彈藥系統。
- **拖式塗裝**：`CompPaintableTurret` 補上 FFF 沒有處理的砲塔頂部、收起時的圖示與調色預覽。配發時套用該部隊的迷彩。三腳架不塗裝。
- **拖式收起與架設**：FFF 的 `MinifiedThing` 不能穿，所以收起型態另寫成 `Apparel_FoldedTurret`，砲塔本身（含已裝的飛彈）收在裡面，架設時交給 FFF 的 `MinifiedThingDeployable`。腰帶層已有東西時改放背包，一樣可以架設。建築沒有 `minifiedDef`，不能用「拆除」收走，只能拾起。舊存檔中收起的拖式仍可架設，之後拾起就變成新的型態。
- **拖式會自動射擊**射程內的任何敵人；要把飛彈留給裝甲目標時請停火。
- **標槍**以 FFF 的 BVR 系統實作：`Verb_LaunchManPortableLoiter` 讓飛彈升空離開畫面，再於指定點俯衝；`GuidanceType_Imaging` 在 8.9 格內鎖定最危險的敵人並追蹤，沒有目標就打指定點。`WarheadEffect_ShapedCharge` 負責直擊傷害。升空路徑由 `Projectile_JavelinLaunch` 計算（朝目標彈出、點火、拉起、往畫面上方爬升，機頭永遠等於行進方向）；`Projectile_MissileLaunchSynced` 讓彈體與尾焰畫在同一時刻，刺針也使用。噴口位置（`offsetY`）要對到貼圖彈尾，換貼圖時一起改。無法在厚岩頂下發射或命中厚岩頂下的目標。
- **CE**：現有的 M72 在 CE 版使用 40mm 榴彈，對突擊步行者幾乎無效，尚未更動。
- **貼圖**：`Source/Art/krita_tow.py`（拖式）、`krita_tow_worn.py`（拖式背負圖，簡化重畫）、`krita_javelin.py`（紅隼二型、標槍）與 `krita_m72.py`（M72），在 Krita 執行。紅隼一型使用作者原稿（原先掛在 M72 名下），由 `export_guns.py` 輸出。拖式的底圖由 `tow_split.py` 自 `TOW/reference.png` 拆出，米色部分成為遮罩。
- **飛行中的飛彈貼圖**：每種反戰車飛彈各有一張，彈頭朝上，在 `Things/Projectile/ROCA/`，由 `Source/Art/krita_atgm.py` 產生：`TOW`（拖式二A型，伸出探針）、`GuidedMissile`（機槍運載車，紅箭-9）、`AntiArmorMissile`（呼叫支援，AGM-114）、`Kestrel` 與 `KestrelII`（紅隼兩型的火箭，依中科院展示的實彈）。標槍在 `krita_javelin.py`。尾焰由特效產生，不畫在貼圖上。原版與 CE 共用同一張圖，改 `drawSize` 時兩邊要一起改。
- **連身工作服貼圖**：重畫順序為 `Source/Art/coverall_bodies.py`（由 DMS 制服描出五種體型的外形，體型不變就不用重跑）→ 在 Krita 依序執行 `krita_common.py`、`krita_apparel.py`、`krita_coverall.py`，並於第二次呼叫 `flush()` → `apparel_slice.py coverall` 切成 16 張貼圖與遮罩。布料以白灰階繪製供塗裝，名條與軍種條不塗裝。外框沿用衣物的寬度，不套用下面的武器黑邊規則。
- **飛行服與飛行頭盔貼圖**：做法同上，外形共用 `coverall_bodies.json`；在 Krita 依序執行 `krita_common.py`、`krita_apparel.py`、`krita_flight.py`，並於第二次呼叫 `flush()` → `apparel_slice.py flight` 切成 30 張貼圖與遮罩。可塗裝的只有飛行服布料與盔殼；抗 G 褲、救生背心、吊帶、遮陽鏡與氧氣面罩不塗裝。穿戴時遮陽鏡是半透明的：頭盔貼圖在鏡片處挖空，`FlightGlass*`（鏡片）與 `FlightLining`（內襯）由 `renderNodeProperties` 另外疊上；深淺由 `krita_flight.py` 的 `TINT` 決定。物品圖示的鏡片仍是實色。
- **黑邊**：全部武器貼圖統一為原版粗細：128px 貼圖上 3px，即遊戲內 0.0234 格。貼圖內部不留純黑線，改為周圍顏色的深色過渡；工兵鏟的孔洞除外。
  - 工具是 `Source/Art/outline_width.py`。既有武器的原圖在 `Source/Art/WeaponOriginals`，`--all` 由原圖重新產生貼圖；`export_guns.py` 輸出時會自動更新原圖並套用。顯示尺寸不是 1 格的武器要登記在 `DRAW`。
  - Krita 腳本重新輸出後，依序執行 `--set 1.6 …/TOW_Base.png`、`--drawn`，再執行 `tow_bake.py`。

## 4. 規則

### 4.1 人數

人數＝`ROCARankUtil.ColonySoldierCount()`：所有地圖與商隊中已入伍的殖民者，不含平民與任務寄宿者。以送出申請當下為準；人數為 0 時不可申請。

### 4.2 配額（建議）

```
每個欄位的上限 = Clamp( Ceil(人數 × perSoldier), minCount, maxCount )
同一欄位內所有品項的申請數量合計不得超過上限
```

| 欄位 | perSoldier | 最少 | 最多 | 6 人 | 10 人 | 16 人 |
|---|---|---|---|---|---|---|
| 步槍、頭盔、制服、面具、背心、護目 | 0.5 | 2 | 12 | 3 | 5 | 8 |
| 手槍、夜視 | 0.25 | 1 | 6 | 2 | 3 | 4 |
| 專用武器（一般） | 0.125 | 1 | 3 | 1 | 2 | 2 |
| 火力、迫砲、防空、裝甲：步槍 | 0.25 | 1 | 6 | 2 | 3 | 4 |
| 火力：專用武器 | 0.25 | 1 | 6 | 2 | 3 | 4 |
| 特勤：主武器、頭盔、制服、面具、背心 | 0.25 | 1 | 6 | 2 | 3 | 4 |
| 迫砲、刺針發射具 | 0.125 | 1 | 3 | 1 | 2 | 2 |
| 迫砲彈（發） | 2 | 10 | 40 | 12 | 20 | 32 |
| 刺針飛彈（枚） | 0.25 | 2 | 6 | 2 | 3 | 4 |
| 步兵搜索雷達 | 0 | 1 | 1 | 1 | 1 | 1 |
| 步行框架、武器架 | 0.05 | 1 | 2 | — | — | — |
| 肩部模塊（五種共用） | 0.1 | 2 | 4 | — | — | — |

步行框架在 20 人時每期 1 具，21 人以上 2 具。一般欄位一次可補充半個部隊，兩期可換裝一輪。合作等級只開放品項，不增加數量。

### 4.3 品質與轉手（建議）

| 合作等級 | 補給品質 | 該等級捐贈最低品質 |
|---|---|---|
| 2～3 | 粗劣（Poor） | 普通 |
| 4～5 | 普通（Normal） | 良好 |
| 6 | 普通（Normal） | 極佳 |

有品質的補給品一律滿耐久，品質永遠低於當時的捐贈標準，因此 `DMCDonation.Evaluate` 會直接拒收，玩家不能把免費補給捐回去推戰線，也不必另加標記。此做法只對有品質的物品有效。

沒有品質的品項另外處理：

| 品項 | 能否捐回 | 處理 |
|---|---|---|
| 收起的迫砲與雷達、刺針飛彈、步行框架與武器架 | 否；不是武器或衣物，捐贈頁不列出 | 不用處理 |
| 刺針發射具 | 否；前提是不加 `ROCA` 開頭的衣物標籤 | 複製時注意 |
| 迫砲彈 | Vanilla 否；**CE 可以**（屬於彈藥分類） | 每期最多 40 發。實測可推動的戰線，過高就把迫砲彈排除在捐贈外 |
| `ROCA_Apparel_CBRNMask` | 可以 | 先補上品質 |

迫砲、發射具、飛彈與雷達設為不可交易（建議）。其餘補給品仍可賣給商人，其中復仇者單價最高（市價 1380）。實測 24 人滿額一批的市價：裝甲連加入肩部模塊後約 16,300，介於憲兵連（14,000）與守備連（21,700）之間，因此不限制交易。

### 4.4 例外情況

| 情況 | 處理 |
|---|---|
| 送達前 DMC 覆滅 | 取消在途補給並寄信；之後無法申請 |
| 目的地圖已不存在 | 改送其他玩家據點；沒有據點就每小時重試 |
| 從商隊或臨時地圖用通訊背包申請 | 送到玩家據點；沒有據點則不可申請 |
| 送達前士兵死亡或退伍 | 不影響已核准的數量 |
| 在途時改編部隊 | 已核准的內容不變 |
| 補給中斷事件 | 初版不影響；可日後改為延遲送達 |

## 5. 介面 [C#]

`Dialog_DMC` 再新增一個分頁「補給申請」。視窗寬 860，`TabDrawer` 會自動縮窄分頁，不必改尺寸；仍需確認三種語言的標籤不會被截斷。

```
部隊類型：步兵（合作等級 3）     在籍士兵：6 人
下次可申請：現在                 預計送達：核准後 7～15 天
──────────────────────────────────────────────
步槍                                    已選 3 / 3
 ▣  T65 突擊步槍          現有 4      [−]  1  [+]
 ▣  T65K2 突擊步槍        現有 0      [−]  2  [+]
頭盔                                    已選 2 / 3
 ▣  M1 鋼盔               現有 2      [−]  2  [+]
（制服、面具、背心同上）
──────────────────────────────────────────────
[清除]                          合計 5 件 [送出申請]
```

- 品項依欄位分組，標題列顯示共用配額的用量；列表可捲動。
- 點圖示開啟物品資訊卡。「據點現有」只供參考，不影響配額。
- 等級不足時仍顯示分頁，但停用操作並寫明「需要合作等級 2」，讓玩家知道升級的好處。
- 冷卻中顯示剩餘天數；在途時顯示內容與預計送達區間，不顯示確切時間。
- 編制層級與部隊類型放在獨立的「編制」分頁（「合作」分頁已接近滿版）：上半是目前層級、下一級的條件與升級按鈕；下半是類型清單、條件（未達成者標紅）、各欄位裝備與改編按鈕。
- 「合作」分頁的說明補上等級 2 會開放補給申請。

不直接使用原版 `Dialog_Trade`：它需要交易對象、交易協議和銀價結算，而這裡沒有買賣。只沿用其操作方式。

## 6. 貨櫃

### 6.1 為何不能直接用倉儲貨箱

`ROCA_StorageCrate_*` 的 `thingClass` 是 `Building`，沒有內容物；它的 `CompROCAStoredCargo` 會顯示貨物完整度，也會被視為任務貨箱。因此新增外觀相同、可開啟的補給貨櫃。

### 6.2 Def [XML]

新增 `ROCA_SupplyCrate_Small／Medium／Large`：

- 貼圖、尺寸、重量、耐久與 `ROCA_StorageCrate_*` 一致，同樣不可拆裝；用 `Fortified.CompRelocatable` 整箱搬移（小型可徒手，中、大型要拖板車），但不必放在貨盤上。
- `thingClass` 用 `Building_ROCASupplyCrate`，繼承原版 `Building_Crate`：它有 `ThingOwner`，可用原版「打開」指令，並會存檔內容物。
- 不掛 `CompROCAStoredCargo`。不使用 `CompProperties_LootSpawn`，內容由程式放入。
- 空箱可拆解回收少量鋼鐵。

每批只送一個貨櫃。砲彈與飛彈以一疊為一件；含迫砲或雷達時至少用中型，含步行框架（單件重量達 `supplyHeavyMass` 50 kg）時一律用大型：

| 總件數 | 1～8 | 9～24 | 25 以上 |
|---|---|---|---|
| 尺寸 | 小（1×2） | 中（2×2） | 大（3×2） |

`ROCA_CargoContainer_Medium` 不適用：FFF 的 `CompListedContainer` 在生成時就會填入隨機掉落物。

### 6.3 送達 [C#]

沿用 `QuestPart_ROCALongStorage.Enable` 的做法：

1. `ThingMaker.MakeThing(crateDef)`，設為玩家陣營。
2. 逐件生成裝備、設定品質，以 `TryAcceptThing` 放入。
3. 在 `DropCellFinder.TradeDropSpot` 附近以 `ROCACrates.TryFindLanding`（避開貨盤）選一塊露天空地，用 `ROCA_StorageCrateIncoming` 空投，落地就是建築。
4. 寄出附內容清單與落點的信件。

裝備在送達時才生成；在途只存品項與數量，避免存檔裡留著無人持有的 Thing。

### 6.4 入伍配發

殖民者經「向司令部報到」首次入伍時，每人空投 2 件 BDU 與 1 頂迷彩小帽，不裝貨櫃，直接落在據點。

- 品項、數量與塗裝在 `ROCA_DMC_Settings` 的 `enlistmentIssue`、`enlistmentPaint`；品質同補給申請。
- 每人只發一次（`WorldComponent_DMC.firstIssueDrawn`），退伍再入伍不重發。
- 劇本開場就有軍階的人、潰散殘部等不經入伍視窗者不配發。

### 6.5 入伍資格與服役年齡（2026-12-29 改為依軍階，`-Only age`）

數字依中華民國現行法規，只採最大年齡；法規另訂的最大年限（例如少尉、中尉任官起 12 年）不採用。

| 軍階 | 最大年齡 |
|---|---|
| 二兵～上兵 | 45 |
| 下士～上士 | 50 |
| 三等～一等士官長 | 58 |
| 少尉～上尉 | 50 |
| 少校～上校 | 58 |
| 少將／中將／二級上將 | 57／60／64 |
| 一級上將 | 不限 |

來源：《陸海空軍軍官士官服役條例》第 5、6 條；《志願士兵服役條例》第 5 條；入伍年齡為《志願士兵選訓實施辦法》第 4 條。尉官與校官採第 5 條的除役年齡。

| 項目 | 規則 |
|---|---|
| 入伍 | 生理年齡 32 歲以下 |
| 暴力 | 無法從事暴力工作者不可入伍；開局隊員也不會出現這種人。已在籍者不受影響 |
| 屆齡 | 達到所屬軍階的最大年齡就強制退伍，留在殖民地當平民，不能再入伍。軍官也適用 |
| 升階 | 改依新軍階計算。結訓前就會超過新軍階年齡者不能升（例如 52 歲的三等士官長不能任少尉） |
| 預告 | 屆齡前一年（60 天）發一次信，升階後重新計算；軍籍頁顯示「服役至 50 歲」 |
| 延後 | 受訓中，或正在典禮中擔任主持人或受階者，先等結果 |
| 開局 | 情境限定隊員 16～25 歲 |
| 舊存檔 | 載入時已超過所屬軍階年齡的在籍軍人不受限制（`serviceAgeExempt`） |
| 不適用 | 與司令部失聯或司令部瓦解後不再執行；任務借住的軍人不計 |

各階數值在 `ROCA_Ranks.xml` 的 `maxServiceAge`；`ROCA_DMC_Settings` 有 `serviceLimits`（false 為關閉）、`enlistAgeMax` 與 `serviceAgeWarnYears`；程式在 `Source/ROCALogistic/DMC/DMCServiceAge.cs`。

## 7. 技術架構

### 7.1 新 Def：`ROCA_UnitTypeDef` [XML+C#]

```xml
<ROCALogistic.ROCA_UnitTypeDef>
  <defName>ROCA_Unit_Weapons</defName>
  <label>weapons unit</label>
  <order>1</order>
  <minEchelon>ROCA_Echelon_Company</minEchelon>
  <requiredOfficerRank>ROCA_Rank_Lieutenant</requiredOfficerRank>
  <requiredOfficerBranch>ROCA_Branch_Weapons</requiredOfficerBranch>
  <supplySlots>
    <li>
      <key>Special</key>
      <perSoldier>0.25</perSoldier>
      <minCount>1</minCount>
      <maxCount>6</maxCount>
      <items>
        <li><thingDef>ROCA_Turret_T74GPMG</thingDef><minCooperationLevel>3</minCooperationLevel></li>
        <li><thingDef>ROCA_M72Rocket</thingDef><minCooperationLevel>3</minCooperationLevel></li>
        <li><thingDef>ROCA_M249SAW</thingDef><minCooperationLevel>4</minCooperationLevel></li>
        <li><thingDef>ROCA_FNMAG</thingDef><minCooperationLevel>5</minCooperationLevel></li>
      </items>
    </li>
    <!-- 其他欄位 -->
  </supplySlots>
</ROCALogistic.ROCA_UnitTypeDef>
```

- `key` 對應三語言的欄位名稱。
- `minCooperationLevel` 可另外指定，只有特勤隊使用。
- 新增 `ROCA_EchelonDef`：`order`、`minCooperationLevel`、`minSoldiers`、`minOfficerRank`。
- `requiredOfficerBranch` 留空＝兵科不限。軍階與兵科必須由**同一名**殖民地軍官滿足。
- 目前類型的裝備欄位若在現有合作等級沒有可用品項，介面不顯示該欄位。
- 補給品質放在 `ROCA_CooperationLevelDef.supplyQuality`，與捐贈標準並列，避免日後只改其中一邊。

全域參數加在 `ROCA_DMCSettingsDef`：`supplyCooldownDays = 30`、`supplyDeliveryDays = 7~15`、貨櫃尺寸門檻。

### 7.2 狀態 [C#]

部隊類型是殖民地屬性，放在 `WorldComponent_DMC`：`unitType`（空值時取 `order` 最小者，即步兵）、`lastReorganizeTick`、`echelon`（空值時為排級），以及 `CanReorganize(def)`、`Reorganize(def)`、`CanPromoteEchelon()`、`PromoteEchelon()`。

若存檔的部隊類型已不存在（例如移除 Exosuit Framework），載入後退回步兵，並清除在途清單中失效的品項。

補給狀態比照任務與招募，放在獨立的 `WorldComponent_DMCSupply`：

| 欄位 | 用途 |
|---|---|
| `nextRequestTick` | 下次可申請時間 |
| `arrivalTick` | 在途批次送達時間；−1 表示沒有 |
| `pending` | 品項與數量清單 |
| `destination` | 目的地 `MapParent` |

主要方法：`CanRequest()`、`QuotaFor(slot)`、`Submit(lines, map)`、`TryDeliver()`、`Notify_Collapsed()`。`Submit` 必須重新檢查條件並夾住數量，不能只信任介面。每小時檢查一次送達。

舊存檔沒有這些欄位，載入後取預設值：已達等級 2 的存檔可立即申請。

### 7.3 檔案

| 檔案 | 變更 |
|---|---|
| `Source/ROCALogistic/DMC/DMCSupply.cs` | 新增：WorldComponent、分頁面板、Dev 動作 |
| `Source/ROCALogistic/DMC/ROCA_UnitTypeDef.cs` | 新增：部隊類型、欄位、品項 |
| `Source/ROCALogistic/DMC/Dialog_DMC.cs` | 加入補給分頁與改編區塊 |
| `Source/ROCALogistic/DMC/ROCA_CooperationLevelDef.cs`、`ROCA_DMC_CooperationLevels.xml` | 加入 `supplyQuality` |
| `Source/ROCALogistic/DMC/ROCA_DMCSettingsDef.cs`、`ROCA_DMC_Settings.xml` | 加入參數 |
| `Source/ROCALogistic/DMC/WorldComponent_DMC.cs` | 部隊類型狀態與改編；覆滅時通知補給元件 |
| `Source/ROCALogistic/DMC/ROCA_EchelonDef.cs` | 新增：編制層級 |
| `1.7/Defs/DMC/ROCA_DMC_Echelons.xml` | 新增：四個層級 |
| `1.7/Defs/DMC/ROCA_DMC_UnitTypes.xml` | 新增：裝甲連以外的所有部隊類型 |
| `1.7/Defs/ROCA_TOW.xml`、`1.7/Defs/ROCA_Javelin.xml` | 新增：拖式飛彈架（建築與背負型態）、標槍；CE 數值在同名的 `Patches/*_CE.xml` |
| `1.7/{Vanilla,CombatExtended}/Defs/ThingDefs_Misc/Weapons/AntiArmor.xml` | 新增：拖式槍身與投射物、紅隼一型與二型 |
| `Source/ROCALogistic/Weapons/` | 新增：砲塔塗裝與專用彈藥、標槍發射具與聚能彈頭 |
| `1.7/Exosuit/Defs/ROCA_DMC_UnitType_Armor.xml` | 新增：裝甲連，隨 Exosuit Framework 載入 |
| `1.7/Defs/ROCA_Mortar81.xml` | 新增：便攜式迫砲 |
| `1.7/Defs/ROCA_InfantrySearchRadar.xml`、`1.7/Patches/ROCA_Stinger.xml` | 新增：步兵搜索雷達；FFF 刺針的製作條件 |
| `1.7/CombatExtended/Patches/` | 新增：迫砲與刺針的 CE 補丁 |
| `Textures/` | 迫砲新圖；從 DMSE 複製刺針與雷達貼圖 |
| `1.7/Defs/DMC/ROCA_DMC_Supply.xml` | 新增：三種貨櫃 |
| `1.7/CombatExtended/Patches/ROCA_DMC_CE.xml` | 特勤面具欄位加入 `ROCA_Apparel_CBRNMask` |
| `Languages/*/Keyed/ROCA_DMC.xml` 與對應 DefInjected | 三語言文字 |

不需要新的 Harmony 補丁。

## 8. 實作分期

| 階段 | 內容 | 完成標準 |
|---|---|---|
| S0 | 編制層級與部隊類型 Def；先做步兵、火力、憲兵、特勤（裝備已齊全）；「編制」分頁介面 | 條件判定正確，可升級、改編並存讀檔 |
| S1 | 補給狀態、配額、申請與冷卻、Dev 動作 | 可用 Dev 動作申請，存讀檔後狀態不變 |
| S2 | 補給貨櫃與空投 | 送達、打開後，品項與數量正確 |
| S3 | 介面、信件、三語言文字 | 可由通訊台走完整個流程 |
| S4 | 迫砲連：便攜式迫砲與 CE 補丁 | 可攜帶、部署、射擊、拾起，並能由補給取得 |
| S5 | 防空連：複製刺針與雷達 | 不啟用 DMSE 時，能擊落敵方空投 |
| S6 | 裝甲連：復仇者 | 旅級後可申請；未啟用框架時不出現 |
| S7 | 測試與平衡 | §9 全部通過 |
| 日後 | 部隊類型影響增援兵種、補給中斷延遲 | 另行規劃 |

## 9. 驗證

**實作前要確認：**

1. `Building_Crate` 的內容物會寫入存檔；完整讀檔重進遊戲尚未測 `[UNVERIFIED]`。
2. 舊存檔裡已打包的貨櫃無法再安裝，由 `WorldComponent_DMCSupply.SetDownPacked` 在讀檔後原地放下；還在商隊或空投艙裡的，落到地圖上後每小時檢查一次。
3. `Building_Crate` 改用 `BuildingBase` 而非 `CrateBase` 作父項時，不需互動格即可由殖民者打開；開箱音效已補上。
4. 已收起的迫砲與步行框架可放進貨櫃，取出後完好。
5. 迫砲拾起時，已裝填的砲彈會保留。
6. 只啟用 FFF 時，飛彈功能不會帶來額外的陣地事件（已測）。

**實作後要測試：**

- 等級 1 不可申請；升到等級 2 立即開放。
- 人數 0、1、6、16、24、30 的配額；同欄位多品項合計不可超過上限。
- 四個編制層級逐級升級，缺一項條件時不可升級；減員後不降級。
- 七種類型在每個合作等級顯示的品項；條件缺一項時不可改編；軍階與兵科分屬兩名軍官時不可改編。
- 改編後軍官陣亡，編制保留；60 天內不可再次改編。
- 每個合作等級的補給品都在捐贈頁被拒收或不列出；CE 迫砲彈另外量測。
- 刺針：有雷達時可接戰空投，雷達關閉時空投照常落地；啟用與不啟用 DMSE 各測一次。
- 未啟用 Exosuit Framework 時沒有裝甲連，也沒有缺少 Def 的錯誤；中途移除框架後存檔可載入。
- 第 29 天不可申請，第 30 天可以；送達時間落在 7～15 天。
- 在途時存讀檔、失去據點、DMC 覆滅。
- 滿額一批的售價合理，特別是火力、特勤與裝甲。
- Vanilla 與 CE 各跑一次，主控台零紅字。自動測試新增獨立的 `supply` 區段，只跑受影響的部分。

## 10. 已決定（2026-12-24）

**本節取代 §3.1、§3.4、§4、§5、§7、§11.4 中與它不符的舊內容**（60 天改編冷卻、配屬排、軍官自動配對、彈藥與裝備同一張申請單）。

| 問題 | 決定 | 實作 |
|---|---|---|
| 改編 | 在編制圖選擇；主官由玩家委任；已編成的單位改編須完成文書 | `DMCFormation.cs`、`DMCFormationPanel.cs`、`DMCReorganization.cs`、`ROCA_DMC_Reorganization.xml` |
| 部隊類型的其他影響 | 部分類型提供地圖外支援 | `ROCA_UnitTypeDef.formations` |
| 彈藥 | 不隨槍附送，單獨申請，初期只有 FMJ | `ROCA_SupplySlot.ammo`、`ammoSlots`（CE 補丁填入） |
| 多個單位 | 每級一個本隊，加三個只提供支援的虛編單位；最大為旅，旅可命名 | `DMCSupportUnit`、`Dialog_NameBrigade`、規則包 `r_brigade` |
| 自行製造迫砲與刺針 | 能，需研究 | 維持原狀 |
| 品質與數量 | 預設 | 維持原狀 |

實作時自行填入、可在 XML 調整的數值：

- 主官：排長中士（射擊 6、社交 3）、連長中尉（射擊 6、社交 6）、營長上尉（社交 7、智識 7）、旅長上校（社交 10、智識 10）。技能只在委任時檢查。
- 營長只要求上尉，因為 13 人與 20 人時每階校官只保證兩名員額，還要供應上一級主官。
- 改編文書：排 2 份、連 3 份、營 4 份；任何一份損毀即作廢。同時只能有一項改編。
- 虛編單位的支援冷卻為一般的 2 倍，由上級單位的主官呼叫。偵察、防空、憲兵、特勤、裝甲不提供支援；高空勤務中隊與空運支援中隊則只提供支援。
- 彈藥每 30 天一次；CE 每人 180 發（360～3600），5.56、7.62、9mm 共用配額。40mm 沒有 FMJ，目前不能申請。
- 舊存檔的配屬排會轉成虛編排。

## 11. 依現實編制的後續規劃

2026-12-23 查證。來源標記：**[官]** 國防部刊物或官員發言；**[報]** 新聞報導；**[網]** 論壇或百科，僅供參考。編制近年變動頻繁，本節取「有哪些兵種、各做什麼」，不追求員額正確。

### 11.1 現實編制重點

| 現實單位 | 查到的內容 | 對應遊戲內容 |
|---|---|---|
| 步兵連 | 連部組、60 迫砲組（三班）、三個步兵排、火力班 **[官 1]** | 步兵；可補 60mm 迫砲 |
| 機步連 81 迫砲排 | 連級建制，連長掌握、排長統一指揮 **[官 2]** | 迫砲連（已做） |
| 聯兵營火力連 | 連部組、監偵排、反裝甲排、迫砲排（以 120mm 為主）、狙擊組 **[官 3]** | 火力連；可擴充為配屬排 |
| 聯兵旅直屬連 | 機步旅與裝甲旅原轄旅部、通資、工兵、反甲、裝騎、保修、衛生各連，108～109 年調整 **[網 4]** | 新類型的主要來源 |
| 反裝甲連 | 2025 年起由各營抽回，升為旅直屬連，專責拖式飛彈 **[報 5]** | 反裝甲連 |
| 無人機連 | 新編為旅直屬連，併入各營的無人機監視組 **[網 6]** | 無人機連 |
| 化學兵 | 屬戰鬥支援部隊，負責煙幕與偵消，可能以排為單位支援聯兵營 **[官 7]** | 化學兵連 |
| 編實步兵營 | 由一年期義務役編成，擔任守備，已開始參加聯勇操演 **[報 8]** | 守備連 |
| 特戰六人小組 | 前觀、前管、狙擊、爆破、通信、救護六職能 **[報 9]** | 特勤隊改版 |
| 兩棲偵察營 | 海龍蛙兵，主力由金門移防澎湖 **[報 10]** | 後期候選 |
| 資電作戰群 | 2026 年起在各軍團成立 **[報 11]** | 通資連 |

### 11.2 候選部隊類型

難度：低 = 只需 Def 與貼圖；中 = 需少量新程式；高 = 新系統。

| 優先 | 類型 | 條件（建議） | 遊戲定位 | 補給品項 | 難度 |
|---|---|---|---|---|---|
| 1 | ~~反裝甲連~~（已完成，§3.8） | 營級；中尉以上，兵科為火力連 | 專剋無人軍團的突擊步行者與機械單位 | 現有 `ROCA_M72Rocket`；新增紅隼火箭、可部署的拖式飛彈架（沿用迫砲的攜帶方式） | 中 |
| 2 | **工兵連** | 連級；中尉以上，兵科不限 | 築城與排爆，補給以工事材料為主 | 現有工兵鏟；新增炸藥包、可部署的沙包組與鐵絲網、地雷 | 中 |
| 3 | ~~衛生連~~（已完成，§3.5） | 連級；中尉以上，兵科不限 | 前線救護，降低長期戰損 | 藥品；新增急救包、可部署的野戰擔架床 | 低～中 |
| 4 | ~~守備連~~（已完成，§3.5） | 連級；中尉以上，兵科不限 | 義務役大量動員：配額高、裝備舊，適合人多的殖民地 | T65 系列、M1 鋼盔、BDU，每人 1 份而非 0.5 份 | 低 |
| 5 | ~~化學兵連~~（已完成，§3.5） | 營級；上尉以上，兵科不限 | 煙幕掩護、毒氣與污染環境作戰 | 防毒面具、煙幕彈；新增背負式噴火器、除污器 | 中 |
| 6 | **無人機連** | 旅級；上尉以上，兵科不限 | 偵察、投彈、巡飛彈 | 現有輕型機器狗；新增偵察無人機、投彈無人機（FFF 有無人機背包與回收機制） | 高 |
| 7 | **通資連** | 旅級；上尉以上，兵科不限 | 支援加成而非火力 | 現有背負式無線電；新增野戰通信中繼、干擾器 | 高 |
| 8 | ~~保修連~~（已完成，§3.5） | 旅級；上尉以上，兵科不限 | 維持機甲與步行框架，搭配裝甲連 | 零件、修理包、機工連身服 | 低～中 |

兵科目前只有步兵、火力、迫砲三種，所以多數新類型寫「兵科不限」。若要讓工兵、衛生、化學、通資各有專屬軍官，需一併新增兵科、晉升課程與支援項目，工作量遠大於部隊類型本身，建議等類型做完再評估。

### 11.3 擴充現有類型

| 類型 | 現實依據 | 建議內容 |
|---|---|---|
| 步兵 | 步兵連建制 60 迫砲組 | 等級 4 起配發 60mm 迫砲：更輕、射程更短，沿用 81mm 的做法 |
| 迫砲連 | 聯兵營迫砲排以 120mm 為主 | 旅級後加入 120mm 迫砲：可拆裝但不可攜帶。CE 有 120mm 彈藥；原版需自訂砲彈 |
| 火力連 | 火力連含狙擊組與監偵排 | 等級 4 加 `ROCA_T93K1SR`（1～2 把），等級 5 加夜視 |
| 防空連 | 刺針以小組配屬各排 | 不採用「等級 4 只發刺針、雷達移到等級 5」：沒有雷達就無法接戰空投，發射具會沒有用處 |
| 特勤隊 | 六人小組各有職能 | 加入狙擊、爆破、通信、救護四個小配額欄位 |
| 憲兵連 | 擔任要地警衛與治安 | 加鎮暴盾、警棍、非致命彈藥，方便俘虜敵人 |

### 11.4 配屬排（已實作，`-Only attach`）

聯兵營是主力連加上配屬的迫砲、反裝甲、狙擊與防空組。升到營級後，部隊可以編入其他類型的「排」，一併申請它們的專用裝備。

| 項目 | 規則 |
|---|---|
| 名額 | 營級 1 個、旅級 2 個（`ROCA_EchelonDef.attachments`） |
| 可配屬的類型 | 有 `attachable` 欄位的類型：火力排、迫砲排、反裝甲排、憲兵排、特勤組。步兵沒有專用欄位，不能配屬 |
| 配發內容 | 只有 `attachable` 欄位，不含步槍、頭盔、制服等通用裝備 |
| 配額 | 該欄位一般配額的一半，無條件進位（`attachmentQuotaFactor`） |
| 條件 | 同該類型的改編條件，但軍官軍階可低一級，最低少尉 |
| 主官 | 一名軍官只能主管一個單位。系統會自動調配：只要排得出人選就算符合。已失去主官的單位不會擋住新的配屬 |
| 冷卻 | 編入不需等待；**解除配屬後** 30 天內不能再編入（`attachmentCooldownDays`）。與主類型的 60 天各自計算 |
| 保留 | 編入後即使軍官陣亡也保留，與主類型相同 |
| 改編成已配屬的類型 | 該排併入主編制，空出名額，不觸發冷卻 |
| 品項重複 | 同一品項只列一次，歸主類型，其次依配屬順序。例如步兵已可申請 T85，配屬憲兵排時不會再多一份 |
| 塗裝 | 整批沿用主類型的塗裝 |

存檔只記 defName；所屬模組移除後，該排會直接消失，不會報錯。程式在 `Source/ROCALogistic/DMC/DMCAttachments.cs`。

新增部隊類型時，把它的專用欄位標上 `<attachable>true</attachable>` 並填 `attachedLabel`，就能配屬。

### 11.5 部隊類型影響補給以外的內容

| 項目 | 內容 |
|---|---|
| 增援兵種 | 呼叫增援時，依主類型換成機槍組、迫砲組或憲兵班 |
| 任務傾向 | 工兵較常接到築城與排爆，衛生連接到傷患後送，化學兵接到毒氣清除 |
| 支援冷卻 | 同類支援冷卻縮短一成，例如迫砲連的 81mm 火力支援 |
| 演訓考核 | 比照聯勇操演：每季一次，限時完成射擊與部署，成績影響下次配額 |

### 11.6 建議順序

1. ~~配屬排（§11.4）~~：已完成。
2. ~~守備連~~（已完成）、**火力連擴充**：幾乎只改 Def，可快速驗證平衡。
3. ~~反裝甲連~~（已完成，§3.8）。
4. ~~防空連~~（S5，已完成）、~~裝甲連~~（S6，已完成）。
5. ~~衛生連、化學兵連~~（已完成，沿用現有物品）、**工兵連**：需要新物品與貼圖。
6. ~~保修連~~（已完成）、**無人機連、通資連**：依賴較大的系統，最後做。

### 11.7 來源

1. [國防部：步兵排、連陣地防禦射擊圖卡調製之研究](https://www.mnd.gov.tw/NewUpload/202311/2.%E6%AD%A5%E5%85%B5%E6%8E%92%E3%80%81%E9%80%A3%E9%99%A3%E5%9C%B0%E9%98%B2%E7%A6%A6%E5%B0%84%E6%93%8A%E5%9C%96%E5%8D%A1%E8%AA%BF%E8%A3%BD%E4%B9%8B%E7%A0%94%E7%A9%B6_031599.pdf)
2. [國防部刊物檔案 25922（機步連 81 迫砲排）](https://www.mnd.gov.tw/File/25922)
3. [裝甲兵季刊：聯合兵種營火力連編裝與作戰運用精進之芻議（上）](https://www.mnd.gov.tw/NewUpload/202306/01%E8%81%AF%E5%90%88%E5%85%B5%E7%A8%AE%E7%87%9F%E7%81%AB%E5%8A%9B%E9%80%A3%E7%B7%A8%E8%A3%9D%E8%88%87%E4%BD%9C%E6%88%B0%E9%81%8B%E7%94%A8%E7%B2%BE%E9%80%B2%E4%B9%8B%E8%8A%BB%E8%AD%B0(%E4%B8%8A)-%E9%99%B3%E5%B0%91%E7%91%8B%E4%B8%AD%E6%A0%A1_500748.pdf)
4. [維基百科鏡像：聯合兵種第五八六旅](https://www.wikiwand.com/zh/%E4%B8%AD%E8%8F%AF%E6%B0%91%E5%9C%8B%E9%99%B8%E8%BB%8D%E8%81%AF%E5%90%88%E5%85%B5%E7%A8%AE%E7%AC%AC%E4%BA%94%E5%85%AB%E5%85%AD%E6%97%85)
5. [自由軍武頻道：反甲連升編為旅直屬連](https://def.ltn.com.tw/article/breakingnews/5264620)
6. [PTT Military：聯合兵種營編制調整](https://www.ptt.cc/bbs/Military/M.1753880505.A.F11.html)；[TVBS：聯兵營編制恐因無人機生變](https://news.tvbs.com.tw/politics/2968560)
7. 國防部刊物中關於化學兵支援聯兵營的文章（搜尋摘要未指明是哪一份檔案，待補連結）
8. [聯合新聞網：義務役編實步兵營進訓聯勇操演](https://udn.com/news/story/10930/9301004)
9. [風傳媒：特戰六人小組](https://www.storm.mg/article/4534340)
10. [聯合新聞網：海龍蛙兵移防澎湖](https://udn.com/news/story/10930/9053535)
11. [聯合新聞網：資通電軍部分回歸陸軍](https://udn.com/news/story/10930/9259838)

以上依搜尋摘要整理，未逐篇讀完全文；用到確切員額或裝備數量前，應先核對原文。
