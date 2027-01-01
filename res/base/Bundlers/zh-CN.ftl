#trigger errors
error-trigger-comparison-not-string = trigger 的比较运算符必须是字符串。
error-trigger-comparison-unknown = 未知的 trigger 比较运算符 "{ $value }"，应为 "=="、"!="、">"、">="、"<" 或 "<="。
error-trigger-variable-compare-missing-variable = { $trigger } 的 variableCompare 缺少 variable。
error-trigger-variable-compare-undefined-variable = { $trigger } 的 variableCompare 引用了未定义变量 "{ $variable }"。
error-trigger-variable-compare-invalid-operator = { $trigger } 的 variableCompare 运算符无效。
error-trigger-variable-compare-value-type-mismatch = { $trigger } 的 variableCompare 比较值类型与变量 "{ $variable }" 的类型不一致。
error-trigger-variable-compare-bool-operator = { $trigger } 的 bool 变量 "{ $variable }" 只能使用 == 或 != 比较。
error-trigger-spawn-unit-missing-entity = { $trigger } 的 spawnUnit 缺少 entity。
error-trigger-spawn-unit-entity-not-registered = { $trigger } 的 spawnUnit 引用了未注册实体 "{ $entity }"。
error-trigger-spawn-unit-missing-at = { $trigger } 的 spawnUnit 缺少 at。
error-trigger-spawn-unit-undefined-region = { $trigger } 的 spawnUnit 引用了未定义区域 "{ $at }"。
error-trigger-spawn-unit-region-not-point = { $trigger } 的 spawnUnit 区域 "{ $at }" 必须是 point 形状。
error-trigger-set-variable-missing-variable = { $trigger } 的 setVariable 缺少 variable。
error-trigger-set-variable-undefined-variable = { $trigger } 的 setVariable 引用了未定义变量 "{ $variable }"。
error-trigger-set-variable-value-type-mismatch = { $trigger } 的 setVariable 值类型与变量 "{ $variable }" 的类型不一致。
error-trigger-call-trigger-missing-trigger = { $trigger } 的 callTrigger 缺少 trigger。
error-trigger-call-trigger-undefined-trigger = { $trigger } 的 callTrigger 引用了未定义触发器 "{ $target }"。
error-trigger-player-spawn-owner-invalid = { $trigger } 的 playerSpawnPoint 指定了无效的玩家 "{ $owner }"，玩家 ID 必须为非负整数。
error-trigger-player-spawn-missing-at = { $trigger } 的 playerSpawnPoint 缺少 at。
error-trigger-player-spawn-undefined-region = { $trigger } 的 playerSpawnPoint 引用了未定义区域 "{ $at }"。
error-trigger-player-spawn-region-not-point = { $trigger } 的 playerSpawnPoint 区域 "{ $at }" 必须是 point 形状。

#factions
base-faction-nns-name = 北九星联盟
faction-north-nine-star-motto = 碎星重聚 · 寒原行营

#sandbox
sandbox-title = 战争沙盒
sandbox-place-unit = 放置单位
sandbox-placing = 放置中 (右键取消)
sandbox-delete-selected = 删除选中
sandbox-fog-toggle = 战争迷雾
sandbox-owner-ally = 友方
sandbox-owner-enemy = 敌方
sandbox-owner-neutral = 中立
