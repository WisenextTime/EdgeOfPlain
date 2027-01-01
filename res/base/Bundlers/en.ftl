#trigger errors
error-trigger-comparison-not-string = Trigger comparison operator must be a string.
error-trigger-comparison-unknown = Unknown trigger comparison operator "{ $value }". Expected '==', '!=', '>', '>=', '<' or '<='.
error-trigger-variable-compare-missing-variable = { $trigger } variableCompare is missing variable.
error-trigger-variable-compare-undefined-variable = { $trigger } variableCompare references undefined variable "{ $variable }".
error-trigger-variable-compare-invalid-operator = { $trigger } variableCompare has an invalid operator.
error-trigger-variable-compare-value-type-mismatch = { $trigger } variableCompare value type does not match variable "{ $variable }".
error-trigger-variable-compare-bool-operator = { $trigger } bool variable "{ $variable }" can only be compared with == or !=.
error-trigger-spawn-unit-missing-entity = { $trigger } spawnUnit is missing entity.
error-trigger-spawn-unit-entity-not-registered = { $trigger } spawnUnit references unregistered entity "{ $entity }".
error-trigger-spawn-unit-missing-at = { $trigger } spawnUnit is missing at.
error-trigger-spawn-unit-undefined-region = { $trigger } spawnUnit references undefined region "{ $at }".
error-trigger-spawn-unit-region-not-point = { $trigger } spawnUnit region "{ $at }" must have the point shape.
error-trigger-set-variable-missing-variable = { $trigger } setVariable is missing variable.
error-trigger-set-variable-undefined-variable = { $trigger } setVariable references undefined variable "{ $variable }".
error-trigger-set-variable-value-type-mismatch = { $trigger } setVariable value type does not match variable "{ $variable }".
error-trigger-call-trigger-missing-trigger = { $trigger } callTrigger is missing trigger.
error-trigger-call-trigger-undefined-trigger = { $trigger } callTrigger references undefined trigger "{ $target }".
error-trigger-player-spawn-owner-invalid = { $trigger } playerSpawnPoint has invalid owner "{ $owner }". Owner must be a non-negative player id.
error-trigger-player-spawn-missing-at = { $trigger } playerSpawnPoint is missing at.
error-trigger-player-spawn-undefined-region = { $trigger } playerSpawnPoint references undefined region "{ $at }".
error-trigger-player-spawn-region-not-point = { $trigger } playerSpawnPoint region "{ $at }" must have the point shape.

#factions
base-faction-nns-name = Northern Nine-Star League
faction-north-nine-star-motto = Shattered Stars Reunited · Steppe Command

#sandbox
sandbox-title = War Sandbox
sandbox-place-unit = Place Unit
sandbox-placing = Placing (RMB cancel)
sandbox-delete-selected = Delete Selected
sandbox-fog-toggle = Fog of War
sandbox-owner-ally = Ally
sandbox-owner-enemy = Enemy
sandbox-owner-neutral = Neutral
