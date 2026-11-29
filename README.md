# Dual Blades Speed (DualBladesSpeed) 1.0.0

Plays your hunter's attack motions faster, but only while you have Dual Blades equipped (x2 by default, adjustable from 1 to 10). With the default settings, the Demon Mode walk and turn motions and some dodges are sped up too.

## What it does

- While your own hunter has Dual Blades equipped, the attack motions play faster (x2 by default, adjustable from 1 to 10). Other players' hunters and other weapons are not affected.
- Dual Blades attacks are sped up, Blade Dance included. Drawing, the ordinary roll, the slinger and similar actions keep their normal speed. Some dodges are sped up too (see "Known issues").
- With the default settings, the Demon Mode walk and turn motions are also x2. Their speed is set separately from the attacks (1 to 10).
- Only the playback speed changes. Attack values stay the same, but the shorter motions mean you land more hits per second.

## Requirements

- Monster Hunter: World: Iceborne (PC / Steam), game version 15.23 (build 421810).
- SharpPluginLoader 2.0.0 (https://github.com/Fexty12573/SharpPluginLoader) and the .NET 8 runtime. With another version of SharpPluginLoader some features may switch themselves off.

## Installation

1. Install SharpPluginLoader 2.0.0 first.
2. Extract the zip into the game folder (the folder that contains `MonsterHunterWorld.exe`), so that `nativePC\plugins\CSharp\DualBladesSpeed\DualBladesSpeed.dll` exists.
3. The config file `nativePC\plugins\CSharp\DualBladesSpeed\DualBladesSpeed.json` is created on the first start. Edit it while the game is closed.

## Usage

Install the mod and it works. There are no keys. To turn it off, set `Enabled` (default `true`) to `false` in the config file.

## Settings

Actions are written as `"set:id"`, for example `"3:92"`. Set 3 is the weapon's own action list, set 1 the actions shared by all weapons.

| Setting | Default | Description |
|---|---|---|
| `Name` | `"DualBladesSpeed"` | Config name. Do not change. |
| `Version` | `"1"` | Config-format field, not the mod version. Leave it as it is. |
| `Enabled` | `true` | `false` turns the speed-up off. |
| `Speed` | `2.0` | Playback speed of the attacks (1 = normal speed). Kept between 1 and 10. Start with a low value. |
| `ActionSet` | `3` | The action list that `MinActionId` and `MaxActionId` refer to (3 = the weapon's own list). |
| `MinActionId` | `70` | Lowest action number that counts as an attack. |
| `MaxActionId` | `999` | Highest action number that counts as an attack. |
| `ExtraActions` | `[]` | Actions outside the range that are sped up with `Speed` too, for example `["3:45"]`. |
| `ExcludeActions` | `["3:100"]` | Actions inside the range that keep their normal speed. `3:100` is standing in Demon Mode. |
| `SpecialSpeeds` | `{"3:101": 2.0, "3:102": 2.0, "3:103": 2.0, "3:104": 2.0}` | Actions with their own speed instead of `Speed`, written as `"set:id": speed` (kept between 1 and 10). The defaults are the Demon Mode walk, walk end, turn and walk turn, so raising `Speed` does not change them. |
| `LogActions` | `false` | `true` writes every Dual Blades action (number, name, speed) to `nativePC\plugins\CSharp\Loader\SharpPluginLoader.log`. Use it to find action numbers. |
| `SoloOnly` | `false` | `true` speeds up attacks only while you play alone (see "Multiplayer"). |

## Multiplayer

- With the default settings, attacks are sped up in multiplayer too. Faster attacks give you a clear damage advantage over the other hunters.
- With `SoloOnly` set to `true`, attacks are not sped up while another hunter is in your stage or the quest session has two or more members. The speed-up resumes once you have been alone for 2 seconds.

## Known issues

- The action range that counts as attacks (70 to 999) also contains some dodges, and they are sped up too: for example the Demon Mode dodges (`3:105`, `3:118`) and two dodges outside Demon Mode (`3:142`, `3:143`). Add any action you do not want faster to `ExcludeActions`.

## Uninstallation

Close the game and delete the folder `nativePC\plugins\CSharp\DualBladesSpeed`.

## Disclaimer

- This is an unofficial mod. It is not affiliated with Capcom or Nexus Mods. Monster Hunter is a trademark of Capcom Co., Ltd.
- The mod reads and writes values in the game's memory while the game runs. Back up your save data and use it at your own risk.
- The software is provided "as is", without warranty of any kind (see `LICENSE`). The author is not responsible for any damage resulting from its use.

## Credits

- SharpPluginLoader by Fexty (MIT License): https://github.com/Fexty12573/SharpPluginLoader

## Building from source

1. Install the .NET 8 SDK.
2. Copy `SharpPluginLoader.Core.dll` from `<game>\nativePC\plugins\CSharp\Loader\` into a folder named `ref` next to `DualBladesSpeed.csproj` (or pass the folder with `-p:SplRefDir=<folder>/`).
3. Run `dotnet build -c Release`. The plugin is written to `bin\Release\net8.0\DualBladesSpeed.dll`.

## License

MIT License, Copyright (c) 2026 LoneWolfYamamoto. See `LICENSE` (`LICENSE.txt` in the zip).

Source: https://github.com/LoneWolfYamamoto/DualBladesSpeed

## 日本語

**双剣の攻撃速度アップ**

自分のハンターが双剣を持っているときだけ、攻撃モーションを速く再生します（初期値 2 倍、1〜10 倍で変更可）。初期設定では鬼人化中の歩きと旋回、一部の回避も速くなります。

### 概要

- 自分のハンターが双剣を装備しているときだけ、攻撃モーションを速く再生します（初期値 2 倍、1〜10 倍で変更可）。ほかのプレイヤーのハンターとほかの武器には効きません。
- 乱舞を含む双剣の攻撃が対象です。抜刀、ふつうの前転回避、スリンガーなどは通常の速さのままです。回避の一部も一緒に速くなります（注意点を参照）。
- 初期設定では、鬼人化中の歩きと旋回も 2 倍になります（攻撃とは別に 1〜10 倍で変更可）。
- 変えるのは再生速度だけで、攻撃力は変えません。モーションが短くなるぶん、時間あたりのヒット数が増えます。

### 使い方

導入するだけで動きます。キー操作はありません。止めたいときは、設定の `Enabled`（初期値 `true`）を `false` にします。

### 主な設定

技は `"3:92"` のように、技の一覧の番号と技の番号を `:` でつないで書きます。3 は武器ごとの技、1 は全武器共通の動きです。

- `Speed`（初期値 `2.0`）：攻撃モーションの再生速度で、1 が通常の速さです（1〜10）。まずは低い値から試してください。
- `SpecialSpeeds`（初期値 3:101〜3:104 が `2.0`）：`Speed` とは別の速さにする技で、`"3:101": 2.0` のように技の番号と速さを組で書きます（速さは 1〜10）。初期値は鬼人化中の歩き、歩き終わり、旋回、歩き旋回で、`Speed` を上げてもこちらは変わりません。
- `ExcludeActions`（初期値 `["3:100"]`）：攻撃とみなす範囲の中でも、通常の速さのままにする技です。初期値の 3:100 は鬼人化中の立ち止まりです。
- `ExtraActions`（初期値 `[]`）：範囲の外でも `Speed` で速くする技です。`["3:45"]` のように書きます。
- `LogActions`（初期値 `false`）：`true` にすると、双剣の技の番号、名前、速さを `nativePC\plugins\CSharp\Loader\SharpPluginLoader.log` に書きます。技の番号を調べるときに使います。
- `SoloOnly`（初期値 `false`）：`true` にすると、ソロのときだけ速くします。

全設定は上の英語の Settings の表にあります。

### マルチプレイ

- 初期設定ではマルチプレイでも速くなります。攻撃が速いぶん、ほかのハンターよりダメージではっきり有利になります。
- `SoloOnly` を `true` にすると、同じマップにほかのハンターがいるときや、クエストの参加者が 2 人以上のときは速くしません。ソロの状態が 2 秒続くと再開します。

### 注意点

- 攻撃とみなす番号の範囲（70〜999）には、回避の一部も入っています。たとえば鬼人化中の回避（3:105、3:118）と、鬼人化していないときの回避 2 つ（3:142、3:143）も速くなります。速くしたくない技は `ExcludeActions` に足してください。

### クレジット

- SharpPluginLoader（Fexty、MIT License）：https://github.com/Fexty12573/SharpPluginLoader

### 必要なもの

- Monster Hunter: World: Iceborne（PC / Steam）ver. 15.23（build 421810）
- SharpPluginLoader 2.0.0（https://github.com/Fexty12573/SharpPluginLoader）と .NET 8 ランタイム。ほかの版では一部の機能が止まることがあります。

### 導入

- SharpPluginLoader 2.0.0 を先に導入します。
- zip をゲームフォルダ（`MonsterHunterWorld.exe` のある場所）に展開し、`nativePC\plugins\CSharp\DualBladesSpeed\DualBladesSpeed.dll` の位置に置かれるようにします。
- 設定ファイル `nativePC\plugins\CSharp\DualBladesSpeed\DualBladesSpeed.json` は初回起動時に作られます。編集はゲームを閉じてから行ってください。

### 削除

- ゲームを閉じて `nativePC\plugins\CSharp\DualBladesSpeed` フォルダを削除します。

### 注意

- 非公式の MOD です。Capcom および Nexus Mods とは関係ありません。Monster Hunter は株式会社カプコンの商標です。
- ゲームの実行中にメモリ上の値を読み書きします。セーブデータのバックアップを取り、自己責任でお使いください。
- 無保証です。使用によって生じた損害について、作者は責任を負いません。

### ライセンス

- MIT License（Copyright (c) 2026 LoneWolfYamamoto）。ソース：https://github.com/LoneWolfYamamoto/DualBladesSpeed
