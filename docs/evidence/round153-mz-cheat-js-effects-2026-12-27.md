# G3.2 MZ作弊内联JS效果验证（Node桩，2026-12-27，Round153）

- 目标：在之前“F8面板能开/关闭+注入标志”基础上，验证`MvMzCheats.BuildInlineScript`生成的JS逻辑对游戏对象状态的**实际读改写效果**（GodMode/Noclip/NoEncounter/AlwaysDash/SpeedMultiplier）与默认关闭时不误改。不改产品代码（H仍1.88.6+195e0fda）；不改原件/真实H/APPDATA；未启动游戏/未测魔女；未push。
- 方法：audit helper`r153-cheat-js\helper`引用GTBox.Core，调用产品`MvMzCheats.BuildInlineScript`生成两个文件到audit`scripts`：`cheat-on.js`（GodMode=true,Noclip=true,NoEncounter=true,AlwaysDash=true,SpeedMultiplier=3,InGamePanel=false）与`cheat-off.js`（全默认false,InGamePanel=false）。Node（DSH运行时node.exe）执行`test_cheat.js`，对真实生成脚本在最小JS桩环境跑：
  - `window={}`，localStorage内存桩；`Game_Battler`(hp=100, actor=true; gainHp加血; isActor返回this.actor)、`Game_Player`(isCollided true; updateEncounterCount计数+1; isDashButtonPressed false)、`Game_CharacterBase`(distancePerFrame=0.1)；`$gameParty={}`,`$gamePlayer={}`。
  - eval产品脚本后检查window.__gtboxCheatInstalled及hook后各方法返回值。
- 结果（node_exit=0，两脚本输出）：
  - **on**: `{actorHp:100, enemyHp:50, collided:false, encounterCount:0, dash:true, distance:0.30000000000000004}`→GodMode拦截actor负治疗/敌人仍受伤；Noclip让碰撞=false；NoEncounter使遇敌计数不增；AlwaysDash=true；Speed x3使0.1→0.3。
  - **off**: `{actorHp:50, enemyHp:50, collided:true, encounterCount:1, dash:false, distance:0.1}`→默认关闭全部按原逻辑。
  - `CHEAT_JS_TESTS_PASS` exit0。
- 证据：`H:\File\DeepSeek\gtbox-audit-20261224\r153-cheat-js\{helper,test_cheat.js,helper-build.log,scripts\cheat-on.js,cheat-off.js}`；报告`docs/evidence/round153-mz-cheat-js-effects-2026-12-27.md`。
- 边界：**最小JS桩/合成对象验证，不等于真实MZ游戏内经济/战斗/地图/存档验收**；未测试面板按钮DOM/点击、金币实际增减、地图移动、战斗回合、保存恢复；未验证MZ不同版本/其它游戏兼容；Node桩简化了继承/真实MZ对象行为；未发现/修复新bug，仅证实已实现hook逻辑。真实游戏内效果仍待后续真机验证（单机离线自有游戏）。
