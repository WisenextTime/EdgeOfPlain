#globals
-game-title = Edge of Plain
-game-studio = DBC Studio (provisional)

#game
game-title = { -game-title }
game-studio = { -game-studio }

#ui
single = Single Player
multiplayer = Multiplayer
options = Options
exit = Exit
mods = Mods

campaign = Campaigns
skirmish = Custom\nSkirmishes
battlefield = Battlefield

tooltip-coming = coming soon

#trigger errors
error-trigger-label-named = Trigger "{ $id }"
error-trigger-label-unnamed = Trigger #{ $index }
error-trigger-invalid-definition = Trigger definitions are invalid:
error-trigger-variable-id-missing = Variable #{ $index } is missing an id.
error-trigger-variable-duplicate = Duplicate variable id "{ $id }".
error-trigger-variable-type-invalid = Variable "{ $id }" has an invalid value type.
error-trigger-variable-value-invalid = Trigger variable value must be a TOML boolean or integer.
error-trigger-region-id-missing = Region #{ $index } is missing an id.
error-trigger-region-duplicate = Duplicate region id "{ $id }".
error-trigger-region-invalid-shape = Region "{ $id }" has an invalid shape: { $reason }
error-trigger-rect-size-negative = rectangle dimensions must be non-negative
error-trigger-circle-radius-negative = circle radius must be non-negative
error-trigger-id-missing = Trigger #{ $index } is missing an id.
error-trigger-duplicate = Duplicate trigger id "{ $id }".
error-trigger-mode-invalid = { $trigger } has an invalid mode.
error-trigger-mode-not-string = Trigger mode must be a string ('repeatable' or 'once').
error-trigger-mode-unknown = Unknown trigger mode "{ $value }". Expected 'repeatable' or 'once'.
error-trigger-comparison-not-string = Trigger comparison operator must be a string.
error-trigger-comparison-unknown = Unknown trigger comparison operator "{ $value }". Expected '==', '!=', '>', '>=', '<' or '<='.
error-trigger-events-empty = { $trigger } must have at least one event.
error-trigger-every-tick-invalid = { $trigger } everyTick tick must be positive.
error-trigger-enter-missing-region = { $trigger } enter is missing region.
error-trigger-enter-undefined-region = { $trigger } enter references undefined region "{ $region }".
error-trigger-exit-missing-region = { $trigger } exit is missing region.
error-trigger-exit-undefined-region = { $trigger } exit references undefined region "{ $region }".
error-trigger-condition-unsupported = { $trigger } contains unsupported condition type "{ $type }".
error-trigger-condition-compile-failed = { $trigger } failed to compile a condition.
error-trigger-action-unsupported = { $trigger } contains unsupported action type "{ $type }".
error-trigger-action-compile-failed = { $trigger } failed to compile an action.
error-trigger-call-cycle = callTrigger forms a cycle: { $chain }.
warning-trigger-only-never-unreferenced = Trigger "{ $id }" only has never events and is not referenced by any callTrigger.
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

#mod errors
error-mod-dependency-not-loaded = Mod "{ $mod }" depends on "{ $dependency }", which was not loaded.
error-mod-initialize-failed = Mod "{ $mod }" failed to initialize: { $error }
error-mod-cannot-load = Mod "{ $mod }" cannot be loaded: { $problem }.
error-mod-dependency-id-missing = it declares a dependency without an id
error-mod-dependency-not-registered = it depends on "{ $dependency }", which is not registered
error-mod-dependency-version-missing = it depends on "{ $dependency }", but a version is missing on one side
error-mod-dependency-version-too-old = it requires "{ $dependency }" >= { $required }, but { $actual } is registered
error-mod-dependency-cycle = Cyclic mod dependency detected among: { $mods }.
warning-mod-package-dependency-cycle = Cyclic mod dependency detected among packages: { $mods }; they will be loaded in id order.
error-mod-discovery-already-run = Mod discovery has already run.
error-mod-open-package-failed = Failed to open mod package "{ $path }": { $error }
error-mod-load-package-failed = Failed to load mod package "{ $file }" as "{ $mod }": { $error }
error-mod-mount-assets-failed = Failed to mount the assets of { $count } mod(s): { $mods }.
error-mod-already-committed = Mods have already been committed.
error-mod-already-loaded = Mods are already loaded.
error-mod-path-not-physical = `{ $path }` is not backed by a physical file system, so mod packages cannot be opened from it.
error-mod-package-manifest-missing = "{ $file }" has no { $manifest }.
error-mod-managed-entry-missing = "{ $file }" contains managed assemblies but no { $entry } implementation.
warning-mod-package-loading-disabled = Mod package loading is disabled; only the core content will be loaded.
warning-mod-directory-missing = Mod directory does not exist, no mod was loaded.
error-mod-manifest-invalid-id = { $manifest } in "{ $file }" has an invalid id.
error-mod-manifest-missing = "{ $file }" does not contain { $manifest }.
error-mod-namespace-invalid = Mod "{ $id }" uses an invalid namespace.
warning-mod-assets-directory-missing = Mod "{ $mod }" does not contain directory "{ $directory }/".
error-mod-mount-namespace-failed = Namespace of mod "{ $mod }" mount failed: { $error }
error-mod-override-target-missing = { $directory }/{ $target }/ in mod "{ $mod }" will be ignored because the target namespace does not exist.
error-mod-dependency-file-missing = Dependency manifest of mod "{ $mod }" points to a missing file: { $path }
error-mod-assembly-load-failed = Mod "{ $mod }": failed to load assembly "{ $assembly }": { $error }
error-mod-entrypoint-create-failed = Mod "{ $mod }": failed to create entry point "{ $type }": { $error }
warning-mod-bundled-version-mismatch = Mod "{ $mod }" bundles "{ $assembly }" { $bundled }, but dependency "{ $provider }" provides { $provided }; the dependency version will be used.
error-mod-type-load-failed = Mod "{ $mod }": type load error in "{ $assembly }": { $error }
error-mod-cache-not-physical = `{ $path }` is not backed by a physical file system, so mod assemblies cannot be loaded from it.
error-mod-load-resources-failed = Failed to load resources in "{ $path }": { $error }
error-mod-content-empty = The file does not describe any content.
error-mod-load-content-failed = Failed to load "{ $file }": { $error }
warning-mod-duplicate-assembly = Assembly "{ $assembly }" is shipped by both mod "{ $existing }" and mod "{ $mod }"; mods that do not declare a dependency will keep using the first one.
