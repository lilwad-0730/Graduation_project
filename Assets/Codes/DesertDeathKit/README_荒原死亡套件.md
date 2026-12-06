# 荒原死亡套件（DesertDeathKit）★1204

> **12/6 改成第 4 次死**（M：「結合風吹四次就死掉繼續我們的」）：被風吹第 4 次（組員 12/6 的四角冰藍霜四角全滿）死，就走滿屏的霜（取代黑屏）→ 兩個世界 → 回復活點。`DesertFiveHits` 已關（`Enabled = false`），次數照 Player.prefab 的 4。
> 下面寫的「五次」「冰晶殘留」「整片霜只剩黑色的她」是 12/4 的設計：四個角的霜現在用組員的 `BraceFrostFX`，那一版沒有「整片霜只剩黑色的她」，死掉時四角全滿停一下就直接變成滿屏的霜。

M 12/4 的設計：

- 被風吹五次才死。被吹到一次，畫面一角留一塊霜（左上 → 右上 → 左下 → 右下），一直留到死；緊貼在岩壁後面不算。
- 第五次（死）：整片霜蓋滿，只剩變黑的她，接著整個畫面變成滿屏的霜，取代原本的黑屏。
- 霜退開後，畫面分成上下兩個世界。上面是灰黑色的世界，有雕像、瓦罐、台階，她是原本的樣子，往前走到光球。
  下面是白色的世界，只有她的黑影（站得越高越大）和鳥的黑影。
- 碰到光球後出現白光，她回到目前的復活點。第一次死走完整的一段（約 20 秒），之後再死只走後半段（約 6 秒）。
- 被鳥撞到、掉進坑裡：照原本黑屏重生。四個角的霜在黑幕裡清掉，復活後畫面沒有霜（M 12/4：「鳥撞到一樣黑屏，復活後去掉霜（等同直接五次才死）」）。
  要讓這些死法也走白霜和兩個世界，把 `DesertDeathKit.InterceptOtherDeaths` 改成 true。

## 檔案（每個都可以單獨刪掉）

| 檔案 | 做什麼 | 刪掉會怎樣 |
|---|---|---|
| DesertDeathKit.cs | 核心：接手「被風吹第五次」的死亡、依序跑模組、滿屏的霜、重生 | 整包失效，回到原本的黑屏重生 |
| DesertFiveHits.cs | 只在荒原把石化死亡次數從 3 改成 5 | 回到 3 次 |
| DesertDeathFreeze.cs | 整片霜只剩黑色的她，再變成滿屏的霜 | 死掉直接變成滿屏的霜 |
| DesertLimbo.cs | 兩個世界：雕像、瓦罐、台階、光球 | 滿屏的霜之後直接回復活點 |
| DesertLimboShadow.cs | 下面世界裡她的影子 | 下面的世界沒有她的影子 |
| DesertLimboBirds.cs | 下面世界裡的鳥影 | 下面的世界沒有鳥 |

每個模組都有 `Enabled` 開關（例如 `DesertLimbo.Enabled = false`），不用刪檔也能關。

要整包拿掉：刪掉 DesertDeathKit 資料夾和 `Assets/Resources/DesertLimbo/`（12/6 確認：拿掉這兩個資料夾，專案照樣編譯 0 錯誤；場景、預製物都沒有掛套件的元件，進荒原時自動裝上）。只想先關掉：`DesertDeathKit.Enabled = false`。隊友的檔案只有兩個小接口：

- **PlayerRespawnSystem**：`DeathInterceptor` 和 `BypassDeathInterceptorOnce`。沒有人掛的時候，跟原本完全一樣。
- **BraceFrostFX**：提供三個接口，`BeginDeathCover`、`ResetForDeath`、`Suppressed`。

## 素材：Assets/Resources/DesertLimbo/

★12/6 起放的是正式圖（九件雕像、瓦罐都三關審完）。要換圖，用一樣的檔名覆蓋就好，不用改程式；少了哪一張，就會畫成灰色方塊。

- 雕像：statue_jar_woman（頭頂瓦罐的女人）、statue_broken（殘缺的女人）、statue_curled（跪坐蜷縮的女人）、statue_seated（坐著的大雕像）。
- 瓦罐：jar_a、jar_b、jar_c、jar_fallen（倒在地上的瓦罐）、shards（碎片）。
- 其他：block（石台，九宮格切）、orb_glow（光球）、bird_shadow（鳥影，黑色）。

紅線：雕像沒有臉，只用黑白灰；鳥沒有眼睛、嘴、爪。

版面（每樣東西放在哪、台階多高）在 `DesertLimbo.BuildLayout()` 裡。每階台階 0.75 公尺，跳得上去。

## 測試

在測試模式（有 WoNiTa_TESTER.txt）下，進荒原按 **F1**，就會直接死一次，走完整個流程。

Console 裡找這幾個標記：`【荒原死亡套件】`、`【兩個世界】`、`【她的影子】`、`【冰晶殘留】`。

## 兩個世界的做法（給要改的人）

- 世界蓋在荒原場景裡很遠的高空（x = -600、y = 400），不會碰到荒原的任何東西。
- 她被搬過去以後，模型暫時換到圖層 31。主鏡頭暫停 Cinemachine，只拍圖層 30（這個世界）和 31（她）。
- 在兩個世界裡會先暫停三樣東西，離開時照原本的設定還原：
  - 脫困（PlayerUnstuck）
  - 進度存檔（ProgressSave，避免把這裡記成安全位置）
  - 鏡頭邊界鎖（SimpleCameraBounds）
- 離開時，她先回到死掉的位置，鏡頭、圖層、聲音都還原，再交給原本的重生流程。重生時的黑幕被滿屏的霜蓋住，所以全程不會黑屏。
