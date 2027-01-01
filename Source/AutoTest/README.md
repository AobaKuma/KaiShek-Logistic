# ROCA 遊戲內 UI 自動測試與截圖

開發用工具，不隨模組上傳。參考 DMST（Taktikmagier）的 `.source/AutoTest` 寫成。

```powershell
powershell -ExecutionPolicy Bypass -File Source\AutoTest\run_autotest.ps1
```

腳本做的事：

1. 建置 `ROCA.dll`，再把測試 harness 建置到 `<RimWorld>\Mods\_ROCA_AutoTest`（獨立的模組資料夾）。
2. 在 `Source\AutoTest\bin\run` 建立獨立的存檔資料夾（`-savedatafolder`），只啟用 Harmony、五個 DLC、FFF、本模組與 harness。你平常的模組清單、存檔和設定都不會被動到；`Prefs.xml` 從你的設定複製（保留語言），但視窗固定為 1600×900、關閉開發者模式，讓截圖與玩家看到的一致。
3. 用 `-quicktest -rocaautotest` 啟動遊戲。harness 把 quick test 的墜毀劇本換成 `ROCA_Scenario`（固定世界種子），依序開啟本模組的每個 UI、截圖、做檢查，寫報告後關閉遊戲。

產出：

- 報告：`Source\AutoTest\bin\run\ROCA_AutoTest_Report.txt`，每行 `PASS`／`FAIL`，最後列出所有錯誤與警告（`OURS` = 訊息含 ROCA/DMC）。
- 截圖：`Source\AutoTest\bin\run\Screenshots\*.png`。

截圖方式（`WindowCapture.cs`）：Waylith 的 `ScreenCapture`／`ScreenshotTaker` 在這台機器讀不回畫面（不是沒寫檔，就是寫出空白圖），所以改用 Windows 的 `PrintWindow(PW_RENDERFULLCONTENT)` 擷取遊戲視窗、自己編 PNG。幾個要注意的地方：

- `PrintWindow` 回傳的是 DWM 上一次的視窗內容並要求重繪，所以每張圖先擷取一次暖機、等約 1 秒再擷取正式的一張，否則會拿到上一步的畫面。
- 視窗沒有焦點時更新較慢，所以每張圖除了等 30 個畫面外，還至少等 2 秒。視窗被遮住也能截，但不能最小化。
- 浮動選單會在滑鼠遠離時自動關閉，harness 會把它固定在畫面中央（`PinFloatMenu`）。警示列在遊戲前 600 tick 不顯示，所以警示測試前會先推進時間。

參數：`-Seed <字串>`、`-TimeoutMinutes <分鐘>`（預設 20）、`-Width`／`-Height`、`-CombatExtended`、`-NoIdeology`、`-NoBiotech`（檢查沒有 Biotech 時的首領群與研究分頁文字）、`-Dmse`（一併啟用 DMS 與 DMSE，檢查共用的刺針在 DMSE 補丁下仍可用）、`-Exosuit`（一併啟用 Exosuit Framework；不加時 `-Only armor` 改為檢查沒有框架的情況）、`-Language <語言資料夾開頭>`（例如 `ChineseTraditional`；不加時沿用你的語言設定）。

`-CombatExtended -Only ce` 稽核仍停留在原版數值的 Def（射擊、近戰、體積、投射物、護甲、備彈），並實射飛彈與榴彈、讓 NPC 進入黑煙。

## 截圖項目

| 檔名 | 內容 |
|---|---|
| `01_StartDialog` | 劇本開場對話 |
| `02_Gizmos_Officer` | 少尉（步兵科）的指令列：呼叫支援、面具攜行袋（晉升與解除軍籍已移至集合場） |
| `03_ITab_Service_Officer` / `04_ITab_Service_NCO` | 「軍籍」檢視分頁（軍官／士官） |
| `04d_Card_Rank_*` / `04e_Card_NoRank` | 原版「角色」分頁上的官階標籤（軍官／士官）；解除軍籍後不顯示（`-Only card`） |
| `05a_AssemblyGround` / `05b_AssemblyGround_Ceremony` | 集合場的三個指令；在集合場上舉行的晉升典禮 |
| `05c_CeremonyWindow` / `05d_CeremonyWindow_NoPresider` | 晉升典禮視窗（原版儀式版面）；缺主持軍官時的阻擋提示 |
| `05e_Conferral_Quest` / `05f_Conferral_Waiting` / `05g_Conferral_Window` | 司令部授階任務頁；授階軍官在集合場等候；主持軍官與受階者鎖定的典禮視窗 |
| `05_FloatMenu_Promote_Roster` / `05_FloatMenu_Promote` | 集合場的晉升名單、選定軍人後的晉升選單（含阻礙原因） |
| `06_FloatMenu_Support` | 呼叫支援選單（有授予支援且可用時） |
| `07_FloatMenu_RadioComms` | 通訊背包的通訊對象選單（通訊背包與面具袋同在腰帶層，所以背包給中士、面具袋給少尉） |
| `08_Dialog_DischargeConfirm_Roster` / `08_Dialog_DischargeConfirm` | 集合場的解除軍籍名單、確認對話 |
| `09_DMC_1..6_*` | 國防動員司令部畫面六個分頁：戰況、合作、編制、命令、捐獻、人事 |
| `40_DMC_Unit_Platoon` / `41_DMC_Unit_Brigade` | 「編制」分頁：排級步兵；旅級並選取憲兵連（`-Only unit`） |
| `42_DMC_Enlist_Issue` / `43_Enlist_Issue_Dropped` | 入伍視窗的配發說明；空投下來的迷彩 BDU 與小帽（`-Only supply`） |
| `44`～`46_DMC_Supply_*` | 「補給申請」分頁：等級 1 鎖定、選取中、運送中 |
| `48_SupplyCrate_Landed` / `48b_SupplyCrate_Jack` | 補給貨櫃：空投落地、用拖板車搬移 |
| `50`～`53_*Mortar*` | 迫砲連：編制與補給分頁、收起與架設的 81mm 迫砲（`-Only mortar`） |
| `56`～`59_*` | 防空連：編制與補給分頁、刺針瞄準與發射，`58b_Radar` 為架設與收起的步兵搜索雷達（`-Only airdefense`） |
| `61`～`63_*` | 裝甲連：編制與補給分頁、駕駛中的復仇者（`-Only armor -Exosuit`） |
| `72`～`77_Avenger*` | 復仇者五個模塊的四個方向、防空系統的機槍掃射、火箭連射、機炮持在手上與開火（`-Only modules -Exosuit`，可再加 `-CombatExtended` 或 `-Dmse`） |
| `78_UnmannedAvenger*`、`79_UnmannedAvenger_Intercept` | 無人駕駛的復仇者：裝備分頁、開火與攔截敵方空投艙；另測出擊、返航，以及 CE 下的彈匣、換彈按鈕、交付彈藥與命中體積（`-Only drone -Exosuit`，可再加 `-CombatExtended`） |
| `81`～`83_*` | 服役年齡：人事分頁、入伍視窗、軍籍頁（`-Only age`） |
| `60_Stinger_Worn`、`71_Javelin_Worn` | 背負的刺針與標槍發射具：五種體型（欄）、四個方向（列）（`-Only stinger`） |
| `84_Coverall_Worn` | 保修員連身工作服：五種體型（欄）、四個方向（列），右側為地面圖示（`-Only coverall`） |
| `85_FlightSuit_Worn` / `86_FlightSuit_Oxygen`（倒地：`_Downed`） | 飛行服與飛行頭盔：橘色配遮陽鏡、橄欖綠配氧氣面罩（`-Only flight`） |
| `87_HazmatSuit_Worn` | A 級防護服：五種體型（欄）、四個方向（列），右側為地面圖示；面窗看得到臉（內裡→頭→衣服→玻璃）；另測毒氣、疾病與傷口感染的防護，以及互斥（`-Only hazmat`） |
| `87_DMC_Supply_HazmatSuit` | 化學兵連在合作等級 4 申請 A 級防護服，實際空投並核對箱內數量（`-Only hazmat`） |
| `88_M1Helmet_Worn` / `89_PASGT_Worn` / `90_NVGPouch_Worn` | M1 鋼盔、PASGT、夜視鏡袋：五種體型（欄）、四個方向（列），右側為地面圖示（`-Only helmets`） |
| `160`～`166_Bunk_*` | 雙層床：空床、四個方向各睡四人、遠景、起床後的床主名字、醫療與受損、建造選單（`-Only bunk`） |
| `91_Crates_Left` / `92_Crates_Right` | 倉儲任務的各種貨箱：四個方向（列）（`-Only crates`） |
| `91b_Liquids` / `91c_Leaking` / `91d_Fire` | 液體貨物（燃料、化學品）四個方向；受損的化學品桶散發毒氣與檢視面板；燃料罐櫃起火蔓延（`-Only hazards`） |
| `91e_FireDivisionSigns` / `91f_FireDivisionSign_Selected` | 五間倉庫外牆的火災危險等級牌（1～4 與空白），選取時框出讀取的房間（`-Only signs`） |
| `92a_PUFloor_Colours` / `92_PUFloor` / `92b_PUFloor_Fire` | PU 地板：建造時的選色格；上排綠色、燒毀版、原版木地板，下排同色的原版地毯與另外兩種顏色；密閉房間起火與毒氣（`-Only floors`） |
| `93_Factions_Letter` | 舊存檔補上駐軍與無人軍團時的信件；另檢查「建立世界」頁面會放入模組的陣營（`-Only factions`） |
| `17_Storage_Report` | 倉儲任務說明頁尾的倉庫現況（`-Only warehouse`） |
| （無截圖） | 六個合作等級各自的長期倉儲：任務池裡只有該級那一份、條件逐級提高、說明文字與獎懲（`-Only storagelevels`，加 `-Language` 可檢查譯文） |
| `17b_Storage_Alerts` / `17c_Storage_Pallet` | 「貨物正在損壞」與「危險貨物」警示、受損貨箱的檢視面板；空貨盤的檢視面板（`-Only warehouse`） |
| `100_ResearchTree` | 研究分頁；另檢查節點位置、各物品所屬研究、舊存檔的研究遷移（`-Only progression`，可加 `-CombatExtended`、`-Exosuit`、`-Dmse`） |
| `101_DecoyStation`～`106_Intelligence` | 誘敵電台、確認框、首領抵達信件、首領群、野戰指揮車三個方向、地上的三件情報（加 `-Dmse` 時與 DMS 的首領掉落物並排）；另檢查三個首領群的召喚、戰敗重來、擊敗、解析與波次（`-Only bossgroup`，可加 `-NoBiotech`） |
| `110_Credit_ServiceTab`～`112_Refresher_Quest` | 停年抵免的服役分頁、晉升選單裡的在職進修、進修任務；另檢查抵免的上限、來源與歸零（`-Only credit`） |
| `113_Campaign_Situation` / `114_Campaign_Cooperation` / `115_Campaign_Orders` | 戰況分頁的階段與下一步、合作分頁、命令分頁；另檢查逾期命令離開清單、合作等級的情報條件、M10 直接下達、舊存檔的情報遷移（`-Only campaign`，可加 `-NoBiotech`） |
| `116_Norimco_StandsDown` | 無人軍團的專屬名稱（含舊存檔改名）、敵對名單、入伍前中立（不襲擊、無前哨、倉儲無襲擊、誘敵電台停用）、加入司令部後立即敵對（`-Only norimco`） |
| `93_Pallets` | 三種貨盤（空的與放上貨箱），以及四個方向的油壓拖板車 |
| `93b_Pallets_Plastic` | 三種塑膠貨盤：正面、側面、放上貨箱（`-Only crates`） |
| `170_Unlock_*` / `171_Unlocked_*` | 兩種補給貨櫃：按下解鎖後選擇人員、解鎖後（`-Only containers`） |
| `94_Containers` | 兩種配色的 2×3 補給貨櫃，各四個方向 |
| `95_SupplyDepot` / `96_CommandNode` | 無人軍團前哨裡的補給貨櫃 |
| `26a_Transport_Landing`～`26e_Transport_Takeoff` | 聯絡運輸機與原版帝國穿梭機並排：降落、停放、遠景、選取、起飛；`26f`～`26h_Transport_Rotations*` 為北、南、東、西四向同時降落、停放、起飛（`-Only transport`） |
| `26i_Canteen_Landing`～`26k_Canteen_Close` | 小蜜蜂運輸機（藍色改裝版）四個方向的降落、停放與近看（`-Only canteen`） |
| `26l_Canteen_Open`、`26m_Canteen_Trade` | 小蜜蜂運輸機來訪：降落後營業中、交易視窗（`-Only canteen`） |
| `88_BlackBox_Wrecks`～`88_BlackBox_Home` | M12 回收黑盒子：兩套墜毀運輸機各四向、任務頁、墜機地點、拆黑盒子、等候中的運輸機、載人回到殖民地（`-Only blackbox`） |
| `87_Pilot_Quest` / `87_Pilot_Found` / `87_Pilot_Pursuers` / `87_Pilot_Transport` / `87_Pilot_Takeoff` | M11 飛行員搜救：任務說明、倒地的飛行員、四個方向的追兵、等候中的運輸機、載著飛行員起飛（`-Only pilot`） |
| `150`～`152_MuzzleFlash_*` | Muzzle Flash 相容：手持、架設、機體武器各方向的槍口火焰；另檢查每把武器都有設定（`-Only muzzleflash -MuzzleFlash -Exosuit`，可再加 `-CombatExtended`，程式在 `AutoTest.MuzzleFlash.cs`） |
| `155_LaunchFx_*` | 重型武器的發射效果：砲尾噴焰（`_1_Flame`）、煙與揚塵（`_2_Smoke`）、飛行尾焰與殘塵（`_3_Flight`），朝東與朝南（`-Only launchfx -Exosuit`，可加 `-CombatExtended`、`-MuzzleFlash`） |
| `170_ATGM_*` | 各種反戰車飛彈與紅隼火箭由自己的武器、能力或支援射出時的飛行貼圖，朝東與朝北；另檢查每種都有自己的投射物與貼圖（`-Only atgm`，可加 `-CombatExtended`，程式在 `AutoTest.Atgm.cs`） |
| `64`～`70_*` | 反裝甲連：編制與補給分頁、配發的裝備、架設好的拖式、`67a`、`99_TOW_Worn`、`99b` 背負的拖式（後兩張在 `-Only stinger`）、標槍瞄準、升空與俯衝（`-Only antiarmor`） |
| `96a`～`96d_WeaponBalance_*` | 武器平衡表：靶場量測中、量測後的表格（只在 `-Only balance1`～`balance4` 時執行，僅原版規則） |
| `97a`～`97c_T74_*` | T74 排用機槍：架設射擊、朝北與朝西、體型 1.1 手持射擊（`-Only t74`，可加 `-CombatExtended`） |
| `97d`、`97e_FNMAG_*` | FN MAG：收在背包時的架設按鈕、架設射擊；另檢查存讀檔、收回同一把槍、拆除還槍（`-Only fnmag`，可加 `-CombatExtended`） |
| `98_T91GMG_Worn`、`98a`～`98c` | T91 榴彈機槍：背負（五種體型、四個方向）、背著、架設射擊、朝北與朝西（`-Only t91`，可加 `-CombatExtended`） |
| `72`～`80_*` | 守備、衛生、化學兵、保修連：編制與補給分頁、大面積煙幕（`-Only services`） |
| `140_Supply_Soldiers_Poor`～`146_Purchase_Opened` | 「補給申請」的兵員表單（戰功不足、可申請、運送中）、搭運輸機報到的步兵、倉儲貨物的認購信、認購後的貨箱與打開後；另檢查拒絕與逾時、各種貨箱的平均市價、合作等級不受影響、存讀檔（`-Only exchange`，可加 `-CombatExtended`，程式在 `AutoTest.Exchange.cs`） |
| `54` / `55_*Attached` | 配屬排：編制分頁與合併後的補給清單（`-Only formation`） |
| `120_Aviation_*`～`123_Aviation_Standby` | 高空勤務中隊與空運支援中隊：編制分頁、選點時的機身虛影（可降落與不可降落）、六名涼山特勤隊員下機、待命的運輸機；另測起飛後組成遠行隊、降落到另一張地圖、遣返與冷卻天數（`-Only aviation`，程式在 `AutoTest.Aviation.cs`） |
| `125_Freight_Loaded`、`126_Freight_Dock_*`、`127_Freight_Takeoff`、`128_Freight_Platform_*`、`129_Freight_Platform_EdgeOfScreen` | 供應合約的交付：聯絡運輸機降落、搬運上機、9×9 裝卸場朝四個方向時的停放與裝載，舊存檔桅杆轉成平台、逾期離開與被摧毀（`-Only freight`，程式在 `AutoTest.Freight.cs`） |
| `10_DMC_Enlist` | 入伍名單視窗 |
| `11_DMC_Broadcast` / `12_DMC_DeadChannel` | 接觸前的招募廣播、崩潰後的死頻道 |
| `13_Alert_FrontCritical` | 戰線危急警示 |
| `14_MaskPouch_Deployed` | 面具展開後的人物與切換鈕 |
| `15_MusterSpot` | 集合點的指令（需 Ideology） |
| `16_Insignia_AllRanks` | 全部軍階的軍銜章（harness 自帶的展示視窗，以 `ROCAInsignia.Draw` 繪製） |
| `17_Quest_*` | 每個能在開局條件下生成的 ROCA 任務，在任務分頁中的樣子 |
| `18_Footlocker` / `18b_Footlocker_BuildMenu` | 內務櫃四個方向（不應顯示衣物與模特）與原版服裝架對照、床鋪連結；建造選單圖示。`18c_Footlocker_Damaged` 為近看的陰影與刮痕 |
| `78_Statues` / `78b_Statues_Far` / `78c_Statues_BuildMenu` / `78d_Statue_Great` | 蔣中正立像與胸像：四個方向、鋼鐵／大理石／花崗岩／黃金、上漆、拆下打包、藍圖、受損，旁邊是原版大小雕塑、原版人物雕像與人物當對照；拉遠；建造選單（`-Only statues`） |
| `79a_Bronze_Falling` / `79b_Bronze_Studied` / `79c_Bronze_Allies` / `79d_Bronze_Awakening` / `79e_Bronze_Attack` | 來路不明的大型銅像（需 Anomaly）：墜落、調查完成後的指令、召喚的友軍（藍眼）、活化時出現的銅像（紅眼）、襲擊，`79f_Bronze_PalletJack` 用手動油壓拖板車搬留下的蔣中正立像（`-Only bronze`） |
| `19_UniformPaint` | 野戰服與戰術背心、頭盔與迷彩小帽三種外觀（迷彩、黑色、未塗裝），各三個方向與地面圖示 |
| `22_MaskPouch_Paint` | 面具攜行袋的穿戴外觀與塗裝：五種體型（欄）、四個方向（列，西側應看不到），右側為迷彩、黑色、未塗裝的地面圖示。`22b_MaskPouch_BeltLine` 脫掉背心並把 BDU 改成淺灰，背帶末端應對齊 BDU 的腰帶線 |
| `26_Guns` | 有自己貼圖的槍：左側徵召持槍、右側放在地上（`-Only guns`） |
| `130_Type59` | 指揮步行者、突擊步行者、裝甲步行者（列）各四個方向（欄），比對貼圖、塗裝與大小，車身右側掛 ZPL94 主砲、砲塔頂有高射機槍（`-Only type59`） |
| `132_Type59_MainGun`、`133_Type59_Impact` | 突擊步行者以 ZPL94 主砲射擊 18 格外的牆：原版是穩定翼脫殼穿甲彈（彈托脫落），CE 是 CE 自帶的 105mm 砲彈，以及命中瞬間（`-Only type59`） |
| `131_Type59_RoofGun` | 背對目標的突擊步行者只靠砲塔頂的高射機槍，自行轉向並射擊（`-Only type59`；加 `-CombatExtended` 可測 CE） |
| `40_ArmouredWalker_Guns` | 裝甲步行者的兩種主武器（列）與四個方向（欄）；`41_ArmouredWalker_Fires_*` 為各砲射擊瞬間；`42_ArmouredWalker_RoofGun` 為砲塔頂的 54 式自行射擊。報告另列 80 臺的配發比例與實射結果（`-Only walkerguns`） |
| `43_ArmouredWalker_Smoke`、`44_ArmouredWalker_SmokeAI` | 裝甲步行者齊射煙霧彈：玩家指定的煙幕，以及敵方受損後自己放在敵我之間的煙幕；報告另列煙幕寬度、冷卻、AI 條件與舊存檔補發技能（`-Only walkersmoke`） |
| `41a_Carrier_LoiterButton`～`41d_Carrier_EnemyLoiter` | 玩家的機槍運載車發射輕型巡飛彈：按鈕、升空、俯衝；另檢查兩發命中、打完停用、殖民者裝填、對空地盤旋後落下、機槍與導引飛彈不受影響、舊存檔的車補上技能、尾焰貼著彈尾、敵方的車自行發射兩發（不打屋頂下的人與建築，玩家的車不自動發射）（`-Only carrier`，可加 `-CombatExtended`） |
| `25_RadioBackpack` | 背負式無線電（KY-38）的穿戴外觀：五種體型（欄）、四個方向（列）（`-Only radio`） |
| `21a`／`21b_GasMask_*` | T3-75 面具收起／戴上：應在臉、鬍子、頭髮之上，頭盔之下；上排戴頭盔、下排未戴，各四個方向。`23a`／`23b` 為 T3-102（僅 CE） |
| `24_AutoMask_NPC` | 毒氣中的 NPC（上排）自動戴上面具，殖民者（下排）不會；報告另列攜行袋每 tick 的耗時 |
| `20a`～`20d_NightVision_*` | 夜視鏡：未徵召（不顯示）、白天徵召、夜間徵召（加微光）、夜間拉遠；上排戴頭盔、下排未戴，各四個方向 |

新增 UI 時，在 `AutoTest.cs` 的 `Script()` 加一段：開啟 UI → `foreach (int w in Shot("名稱")) yield return w;` → 關閉。每個 `yield return N` 會等 N 個畫面，讓視窗先畫出來再截圖。
