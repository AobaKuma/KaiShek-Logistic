# Relics Of Combined Armageddon — C# 原始碼

本資料夾是模組的 C# 程式專案,編譯後產生 `ROCA.dll`(組件名 `ROCA`;C# 命名空間維持 `ROCALogistic`,
因為 XML 的 `Class="ROCALogistic.*"` 與既有存檔都依賴它,請勿更改),提供 XML 無法達成的進階功能
(目前:面具攜行袋的部署/收納與動態渲染、通訊背包、晉升/技能系統;後續:長期倉儲任務等)。

> CE 專用程式碼在 `Source/ROCA.CE`,編譯成 `1.7/CombatExtended/Assemblies/ROCA.CE.dll`(命名空間 `ROCALogistic.CE`,
> 只在啟用 CE 時載入)。它取代了舊的預編譯 `WeaponUtility.dll`;舊組件的名稱與命名空間和 PLA 系列等模組共用,
> 會依載入順序互相覆蓋。舊的 `WeaponUtilityVanilla.dll`(副武器切換)已無武器使用,一併移除。
> 編譯:`dotnet build Source/ROCA.CE/ROCA.CE.csproj -c Release`(需要已安裝 1.7 版 Combat Extended)。
>
> 模塊彈藥的程式在 Exosuit Framework(`Exosuit.CompModuleAmmo`),`ROCA.dll` 不可引用框架型別。

> 依賴:**Fortified Features Framework** (`AOBA.Framework`)。
> 本模組的重武器限制 (`HeavyEquippableExtension`)、防彈板 (`CompBulletproofPlate`)、
> 傷害阻擋 (`CompProperties_DamageBlocker`)、碾壓 (`CompProperties_TrampleBuildings`) 與
> 補給貨箱 (`Fortified.Building_ListedContainer`) 均引用 `Fortified.dll` 的型別,
> 需在玩家模組清單啟用該框架(`About.xml` 已宣告 `modDependencies`)。

## 需求

- .NET SDK 10(`dotnet --list-sdks`)。RimWorld 1.7 跑在 .NET 10(Waylith),專案目標為 `net10.0`。
- 本機的 RimWorld 1.7 安裝:直接參考遊戲根目錄的 `Assembly-CSharp.dll`、`UnityStubs.dll`
  (提供 UnityEngine.* 型別)、`Waylith.dll`。模組不在 `<RimWorld>/Mods/` 底下時,設定 MSBuild 屬性 `RimWorldDir`。
- NuGet 套件 `Lib.Harmony` 3.0.0-rc.2 — 僅參考,不複製(與 Harmony 模組 1.7 資料夾內的 0Harmony.dll 相同)。
- 選用:`Fortified.dll` 的 `<Reference>`(csproj 內以 `Exists()` 守衛,路徑指向
  `Mods/_Fortified-Framework/1.7/Assemblies/`,找不到時自動略過——純 XML 使用框架 comp 不需此引用)

## 編譯

```bash
dotnet build "Source/ROCALogistic/ROCALogistic.csproj" -c Release
```

輸出會直接寫到 `1.7/Assemblies/ROCA.dll`(由 LoadFolders.xml 的 `<li>1.7</li>`
載入,Vanilla 與 CE 兩條路徑都會吃到)。

無外網時:Harmony 套件已在 NuGet 快取的話,先 `dotnet restore --ignore-failed-sources` 再
`dotnet build --no-restore`。

## 目前內容

| 檔案 | 說明 |
|---|---|
| `ROCALogisticMod.cs` | 進入點,載入時執行 `Harmony.PatchAll()`。 |
| `Comps/CompProperties_MaskPouch.cs` | 面具攜行袋 comp 屬性。 |
| `Comps/CompMaskPouch.cs` | 面具攜行袋邏輯:部署/收納 gizmo、9 秒著裝、施加/移除 `ROCA_Hediff_MaskDeployed`、防止重複戴面罩、隨穿戴者轉移自動清理。非玩家派系的穿戴者在毒氣接近時自動戴上，散去 20 秒後收起（每 60 tick 檢查一次，地圖沒有氣體時直接跳過）。 |
| `Comps/CompProperties_RadioBackpack.cs` | 通訊背包 comp 屬性。 |
| `Comps/CompRadioBackpack.cs` | 通訊背包:行動通訊選單(交易信標由 `Patch_MobileTradeBeacon` 提供)。 |
| `HarmonyPatches/Patch_ToxicWhenBurning.cs` | PU 地板（`1.7/Defs/ROCA_Floors.xml`，貼圖由 `Source/Art/krita_floors.py` 產生）：TerrainDef 或 TerrainTemplateDef（跟地毯一樣每種顏色一個地板，`ToxicFloors.CopyToColours` 在啟動時補上擴充）掛 `ModExtension_ToxicWhenBurning` 時，地板上的火每 150 tick 依火勢放出毒氣。`ToxicFumes.Release` 也供危險貨箱使用；沒有 Biotech 時改為直接傷害同一房間內附近的人。 |
| `Comps/CompBunkBed.cs` | 2×2 的雙層床，掛在原版 `Building_Bed` 上：床位 0、1 為下鋪，2、3 為上鋪，各佔一格。上鋪另印一層在下鋪的人之上；頭部位置的常數要和 `Source/Art/krita_bunkbed.py` 的枕頭一致。朝南時下鋪的頭被上鋪遮住，名字與點選位置改在露出的床墊上。 |
| `HarmonyPatches/Patch_BunkBed.cs` | 讓原版把有 `CompBunkBed` 的床當成四張單人床（床位數、格子、共用、心情、親熱、房間類型、缺床警報），並把睡眠者與名字畫在各自的枕頭上。 |
| `HarmonyPatches/Patch_MobileTradeBeacon.cs` | 讓通訊背包週遭物品可進行軌道貿易。 |
| `Progression/ROCA_RankDef.cs` | 官階 Def（完整官階，二兵～一級上將）：`promoteFrom` 晉升圖、殖民地軍人數門檻、停年、技能門檻、編制員額、技能/支援/被動屬性。 |
| `Progression/ROCA_BranchDef.cs` | 軍官兵科 Def（步兵連/火力連/迫砲連），任官少尉時選擇，依官階累積授予支援與屬性。 |
| `Progression/ROCA_SupportDef.cs`、`SupportWorkers.cs` | 呼叫支援 Def 與 worker：砲擊（含煙幕）、補給空投、駐防司令部增援。需電台或通訊台。 |
| `Progression/SupportWorkers_Air.cs` | 搭聯絡運輸機的支援：`SupportWorker_AirAssault` 放下 `pawns` 指定的人員協同作戰，`SupportWorker_Airlift` 讓運輸機待命供玩家飛一趟（`ROCATransports.StandBy`）。 |
| `Quests/Common/LiaisonTransportArrival.cs` | 聯絡運輸機抵達遠行隊時只放下人貨、自己離開；原版自選落點時改朝東，符合原版檢查的範圍。 |
| `Progression/SupportBarrageUtility.cs` | 砲擊支援：從地圖邊緣（呼叫者背後方向）發射 `projectileDef` 指定的砲彈，排入 FFF `GameComponent_CAS`；依飛行時間提前發射，CE 砲彈以 60° 高角射換算初速。 |
| `Progression/MapComponent_ROCASupport.cs` | 舊存檔相容殼：把舊存檔中尚未落下的砲彈轉交 `GameComponent_CAS`，之後閒置。 |
| `Progression/Hediff_ROCARank.cs` | 兵籍資料：軍階、兵科、經歷、停年、支援冷卻；屬性由軍階+兵科動態組成。 |
| `Progression/ITab_ROCAService.cs` | 「軍籍」檢視分頁（有軍階的 Pawn 才顯示）：軍銜章、兵科、停年、晉升路線與阻礙原因、部隊兵力、經歷、技能、支援狀態、被動效果。啟動時自動掛到所有 Humanlike 種族。 |
| `Progression/Patch_CharacterCardRank.cs` | 在原版「角色」分頁的標籤列（爵位之前）顯示軍銜章與官階，點擊開啟「軍籍」分頁。 |
| `Anomaly/CompLivingBronze.cs` | 來路不明的大型銅像（需 Anomaly）：繼承原版 `CompObelisk`，滿活性時依襲擊點數陸續叫出活化銅像，自己留在原地、活性歸零重新累積；`CompBronzeSummonInteractor` 為調查完成後的增援指令。 |
| `Anomaly/CompLivingBronzeBody.cs` | 活化銅像實體：召喚來的友軍在敵人清空或到時後傳送離開，有機率原地變成蔣中正立像。 |
| `Anomaly/IncidentWorker_GreatBronze.cs` | 墜落事件，沿用原版方尖碑，改用自己的墜落物。 |
| `Progression/ROCAInsignia.cs` | 軍銜章：RankDef 的 `insignia` 可指定 `texPath` 貼圖，否則以程序產生的星/梅花/V 形與槓組合繪製。 |
| `Progression/PromotionCeremony.cs` | 晉升典禮：軍官晉升（受訓任官的階級除外）若部隊中有更高階軍官，須由在場上級主持典禮授階（在集合場上舉行，候選人出列、非值勤軍人列隊觀禮，完成後授階與心情加成）；沒有這樣的軍官時改走 `Quests/Conferral`。 |
| `DMC/DMCRewardChoice.cs`、`DMC/Reward_ROCADMC.cs` | 動員司令部任務的原版獎勵多選一：依 `missionRewardOptions` 建立選項，結算時用 `DMCRewardChoice.Chosen` 讀取玩家接受的那一項；物資由原版 `QuestPart_DropPods` 在 `dmcMissionSuccess` 訊號時空投。 |
| `Quests/Common/ROCARewards.cs` | 只供顯示的獎勵列元件：晉升（受訓、授階）與供應合約每期貨款。新任務的獎勵請放獎勵列，不要寫進說明文字。 |
| `Quests/Conferral/` | 司令部授階任務（`ROCA_OfficerConferral`）：殖民地內無人官階高於新軍階時，動員司令部派一名更高階軍官與護衛搭聯絡運輸機前來，在集合場等候玩家開始典禮，授階後離開。整段來訪由 `QuestPart_ROCAConferral` 管理，典禮沿用 `PromotionCeremony` 與 `Dialog_PromotionCeremony`（主持軍官與受階者鎖定）。 |
| `Progression/Alert_ROCACeremonyAvailable.cs` | 「可舉行晉升典禮」警示。 |
| `Progression/ROCARankUtil.cs` | 晉升判定、技能同步、支援呼叫、Pawn gizmo（兵籍資料/呼叫支援，DevMode 另有測試按鈕），以及集合場使用的選單。 |
| `Progression/Dialog_PromotionCeremony.cs` | 晉升典禮視窗：繼承原版 `Dialog_BeginLordJob` 與 `PawnRoleSelectionWidgetBase`，拖曳指定主持軍官、受階者、列隊觀禮者。需任一 DLC（不限 Ideology），沒有時退回浮動選單。 |
| `Progression/AssemblyGround.cs` | 集合場（`ROCA_AssemblyGround`，5x5）：晉升/主持晉升典禮/解除軍籍的 gizmo；`PlaceWorker_RequiresSoldier` 讓它在殖民地有任一軍人後才出現於建造選單。 |

對應 XML:`1.7/Defs/Progression/ROCA_Ranks.xml`、`ROCA_Branches.xml`、`ROCA_Supports.xml`。

> 已移除:`CompOpenableCrate` — T65 武器箱改為香草 `Building_Crate` + `CompLootSpawn`
> (見 `1.7/Defs/ROCA_Buildings.xml`),不再需要自寫開箱邏輯。

對應 XML:`1.7/Defs/ROCA_Hediffs.xml`(部署面具 Hediff + 頭部渲染)、
`1.7/{Vanilla,CombatExtended}/Defs/ThingDefs_Misc/Apparels/Pouches.xml`(面具袋 / 夜視鏡袋)。

> 本沙箱環境無 .NET 工具鏈與外網,無法在此編譯;請在你的開發機執行上述指令。
> 面具的頭部渲染位置(`renderNodeProperties` 的 layer/offset/drawSize)可能需要進遊戲微調。
