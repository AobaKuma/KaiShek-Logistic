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

參數：`-Seed <字串>`、`-TimeoutMinutes <分鐘>`（預設 20）、`-Width`／`-Height`、`-CombatExtended`、`-NoIdeology`、`-Dmse`（一併啟用 DMS 與 DMSE，檢查兩套刺針並存）、`-Exosuit`（一併啟用 Exosuit Framework；不加時 `-Only armor` 改為檢查沒有框架的情況）。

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
| `47` / `48_SupplyCrate_*` | 補給貨櫃：未安裝、已安裝 |
| `50`～`53_*Mortar*` | 迫砲連：編制與補給分頁、收起與架設的 81mm 迫砲（`-Only mortar`） |
| `56`～`59_*` | 防空連：編制與補給分頁、刺針瞄準與發射（`-Only airdefense`） |
| `61`～`63_*` | 裝甲連：編制與補給分頁、駕駛中的復仇者（`-Only armor -Exosuit`） |
| `72`～`77_Avenger*` | 復仇者五個模塊的四個方向、防空系統的機槍掃射、火箭連射、機炮持在手上與開火（`-Only modules -Exosuit`，可再加 `-CombatExtended` 或 `-Dmse`） |
| `81`～`83_*` | 兵籍年齡：人事分頁、入伍視窗、軍籍頁（`-Only age`） |
| `60_Stinger_Worn`、`71_Javelin_Worn` | 背負的刺針與標槍發射具：五種體型（欄）、四個方向（列）（`-Only stinger`） |
| `84_Coverall_Worn` | 保修員連身工作服：五種體型（欄）、四個方向（列），右側為地面圖示（`-Only coverall`） |
| `85_FlightSuit_Worn` / `86_FlightSuit_Oxygen` | 飛行服與飛行頭盔：橘色配遮陽鏡、橄欖綠配氧氣面罩（`-Only flight`） |
| `88_M1Helmet_Worn` / `89_PASGT_Worn` / `90_NVGPouch_Worn` | M1 鋼盔、PASGT、夜視鏡袋：五種體型（欄）、四個方向（列），右側為地面圖示（`-Only helmets`） |
| `91_Crates_Left` / `92_Crates_Right` | 倉儲任務的各種貨箱：四個方向（列）（`-Only crates`） |
| `93_Pallets` | 三種貨盤（空的與放上貨箱），以及四個方向的油壓拖板車 |
| `94_Containers` | 兩種配色的 2×3 補給貨櫃，各四個方向 |
| `95_SupplyDepot` / `96_CommandNode` | 無人軍團前哨裡的補給貨櫃 |
| `87_Pilot_Quest` / `87_Pilot_Found` / `87_Pilot_Pursuers` | M11 飛行員搜救：任務說明、倒地的飛行員、四個方向的追兵（`-Only pilot`） |
| `64`～`70_*` | 反裝甲連：編制與補給分頁、配發的裝備、架設好的拖式、`67a`、`99_TOW_Worn`、`99b` 背負的拖式（後兩張在 `-Only stinger`）、標槍瞄準、升空與俯衝（`-Only antiarmor`） |
| `96a`～`96c_WeaponBalance_*` | 武器平衡表：靶場量測中、量測後的表格（只在 `-Only balance1`～`balance3` 時執行，僅原版規則） |
| `97a`～`97c_T74_*` | T74 排用機槍：架設射擊、朝北與朝西、體型 1.1 手持射擊（`-Only t74`，可加 `-CombatExtended`） |
| `98_T91GMG_Worn`、`98a`～`98c` | T91 榴彈機槍：背負（五種體型、四個方向）、背著、架設射擊、朝北與朝西（`-Only t91`，可加 `-CombatExtended`） |
| `72`～`80_*` | 守備、衛生、化學兵、保修連：編制與補給分頁、大面積煙幕（`-Only services`） |
| `54` / `55_*Attached` | 配屬排：編制分頁與合併後的補給清單（`-Only formation`） |
| `10_DMC_Enlist` | 入伍名單視窗 |
| `11_DMC_Broadcast` / `12_DMC_DeadChannel` | 接觸前的招募廣播、崩潰後的死頻道 |
| `13_Alert_FrontCritical` | 戰線危急警示 |
| `14_MaskPouch_Deployed` | 面具展開後的人物與切換鈕 |
| `15_MusterSpot` | 集合點的指令（需 Ideology） |
| `16_Insignia_AllRanks` | 全部軍階的軍銜章（harness 自帶的展示視窗，以 `ROCAInsignia.Draw` 繪製） |
| `17_Quest_*` | 每個能在開局條件下生成的 ROCA 任務，在任務分頁中的樣子 |
| `18_Footlocker` / `18b_Footlocker_BuildMenu` | 內務櫃四個方向（不應顯示衣物與模特）與原版服裝架對照、床鋪連結；建造選單圖示。`18c_Footlocker_Damaged` 為近看的陰影與刮痕 |
| `19_UniformPaint` | 野戰服與戰術背心、頭盔與迷彩小帽三種外觀（迷彩、黑色、未塗裝），各三個方向與地面圖示 |
| `22_MaskPouch_Paint` | 面具攜行袋的穿戴外觀與塗裝：五種體型（欄）、四個方向（列，西側應看不到），右側為迷彩、黑色、未塗裝的地面圖示。`22b_MaskPouch_BeltLine` 脫掉背心並把 BDU 改成淺灰，背帶末端應對齊 BDU 的腰帶線 |
| `26_Guns` | 有自己貼圖的槍：左側徵召持槍、右側放在地上（`-Only guns`） |
| `25_RadioBackpack` | 背負式無線電（KY-38）的穿戴外觀：五種體型（欄）、四個方向（列）（`-Only radio`） |
| `21a`／`21b_GasMask_*` | T3-75 面具收起／戴上：應在臉、鬍子、頭髮之上，頭盔之下；上排戴頭盔、下排未戴，各四個方向。`23a`／`23b` 為 T3-102（僅 CE） |
| `24_AutoMask_NPC` | 毒氣中的 NPC（上排）自動戴上面具，殖民者（下排）不會；報告另列攜行袋每 tick 的耗時 |
| `20a`～`20d_NightVision_*` | 夜視鏡：未徵召（不顯示）、白天徵召、夜間徵召（加微光）、夜間拉遠；上排戴頭盔、下排未戴，各四個方向 |

新增 UI 時，在 `AutoTest.cs` 的 `Script()` 加一段：開啟 UI → `foreach (int w in Shot("名稱")) yield return w;` → 關閉。每個 `yield return N` 會等 N 個畫面，讓視窗先畫出來再截圖。
