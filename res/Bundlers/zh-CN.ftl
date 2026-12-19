#globals
-game-title = 平原边缘
-game-studio = 大白菜工作室 (暂定)

#game
game-title = { -game-title }
game-studio = { -game-studio }

#ui
single = 单人游戏
multiplayer = 多人游戏
options = 选项
exit = 退出
mods = 模组

campaign = 战役模式
skirmish = 自定义\n遭遇战
battlefield = 世界战场

tooltip-coming = 敬请期待

#trigger errors
error-trigger-label-named = 触发器 "{ $id }"
error-trigger-label-unnamed = 第 { $index } 个触发器
error-trigger-invalid-definition = Trigger 定义无效:
error-trigger-variable-id-missing = 第 { $index } 个变量缺少 id。
error-trigger-variable-duplicate = 重复的变量 id "{ $id }"。
error-trigger-variable-type-invalid = 变量 "{ $id }" 的值类型无效。
error-trigger-variable-value-invalid = trigger 变量值必须是 TOML 布尔值或整数。
error-trigger-region-id-missing = 第 { $index } 个区域缺少 id。
error-trigger-region-duplicate = 重复的区域 id "{ $id }"。
error-trigger-region-invalid-shape = 区域 "{ $id }" 形状无效：{ $reason }
error-trigger-rect-size-negative = 矩形尺寸必须非负。
error-trigger-circle-radius-negative = 圆形半径必须非负。
error-trigger-id-missing = 第 { $index } 个触发器缺少 id。
error-trigger-duplicate = 重复的触发器 id "{ $id }"。
error-trigger-mode-invalid = { $trigger } 的 mode 无效。
error-trigger-mode-not-string = trigger 的 mode 必须是字符串（"repeatable" 或 "once"）。
error-trigger-mode-unknown = 未知的 trigger mode "{ $value }"，应为 "repeatable" 或 "once"。
error-trigger-comparison-not-string = trigger 的比较运算符必须是字符串。
error-trigger-comparison-unknown = 未知的 trigger 比较运算符 "{ $value }"，应为 "=="、"!="、">"、">="、"<" 或 "<="。
error-trigger-events-empty = { $trigger } 至少需要一个事件。
error-trigger-every-tick-invalid = { $trigger } 的 everyTick tick 必须为正整数。
error-trigger-enter-missing-region = { $trigger } 的 enter 缺少 region。
error-trigger-enter-undefined-region = { $trigger } 的 enter 引用了未定义区域 "{ $region }"。
error-trigger-exit-missing-region = { $trigger } 的 exit 缺少 region。
error-trigger-exit-undefined-region = { $trigger } 的 exit 引用了未定义区域 "{ $region }"。
error-trigger-condition-unsupported = { $trigger } 包含不支持的 condition 类型 "{ $type }"。
error-trigger-condition-compile-failed = { $trigger } 的 condition 编译失败。
error-trigger-action-unsupported = { $trigger } 包含不支持的 action 类型 "{ $type }"。
error-trigger-action-compile-failed = { $trigger } 的 action 编译失败。
error-trigger-call-cycle = callTrigger 形成循环调用：{ $chain }。
warning-trigger-only-never-unreferenced = 触发器 "{ $id }" 只含 never 事件，且未被任何 callTrigger 引用。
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

#mod errors
error-mod-dependency-not-loaded = 模组 "{ $mod }" 依赖 "{ $dependency }"，但该依赖尚未加载。
error-mod-initialize-failed = 模组 "{ $mod }" 初始化失败：{ $error }
error-mod-cannot-load = 模组 "{ $mod }" 无法加载：{ $problem }。
error-mod-dependency-id-missing = 它声明了一个缺少 id 的依赖
error-mod-dependency-not-registered = 它依赖 "{ $dependency }"，但该模组未注册
error-mod-dependency-version-missing = 它依赖 "{ $dependency }"，但有一侧缺少版本
error-mod-dependency-version-too-old = 它要求 "{ $dependency }" >= { $required }，但注册的是 { $actual }
error-mod-dependency-cycle = 检测到循环模组依赖：{ $mods }。
warning-mod-package-dependency-cycle = 检测到包之间的循环模组依赖：{ $mods }；将按 id 顺序加载。
error-mod-discovery-already-run = 模组发现流程已经执行过。
error-mod-open-package-failed = 打开模组包 "{ $path }" 失败：{ $error }
error-mod-load-package-failed = 加载模组包 "{ $file }"（模组 "{ $mod }"）失败：{ $error }
error-mod-mount-assets-failed = 挂载 { $count } 个模组的资源失败：{ $mods }。
error-mod-already-committed = 模组已经提交过。
error-mod-already-loaded = 模组已经加载过。
error-mod-path-not-physical = `{ $path }` 不在物理文件系统上，无法从中打开模组包。
error-mod-package-manifest-missing = "{ $file }" 缺少 { $manifest }。
error-mod-managed-entry-missing = "{ $file }" 包含托管程序集，但没有 { $entry } 实现。
warning-mod-package-loading-disabled = 模组包加载已禁用；只会加载核心内容。
warning-mod-directory-missing = 模组目录不存在，没有加载任何模组。
error-mod-manifest-invalid-id = "{ $file }" 中的 { $manifest } 含有无效的 id。
error-mod-manifest-missing = "{ $file }" 不包含 { $manifest }。
error-mod-namespace-invalid = 模组 "{ $id }" 使用了无效的命名空间。
warning-mod-assets-directory-missing = 模组 "{ $mod }" 不包含目录 "{ $directory }/"。
error-mod-mount-namespace-failed = 模组 "{ $mod }" 的命名空间挂载失败：{ $error }
error-mod-override-target-missing = 模组 "{ $mod }" 中的 { $directory }/{ $target }/ 将被忽略，因为目标命名空间不存在。
error-mod-dependency-file-missing = 模组 "{ $mod }" 的依赖清单指向不存在的文件：{ $path }
error-mod-assembly-load-failed = 模组 "{ $mod }"：加载程序集 "{ $assembly }" 失败：{ $error }
error-mod-entrypoint-create-failed = 模组 "{ $mod }"：创建入口点 "{ $type }" 失败：{ $error }
warning-mod-bundled-version-mismatch = 模组 "{ $mod }" 捆绑了 "{ $assembly }" { $bundled }，但依赖 "{ $provider }" 提供了 { $provided }；将使用依赖提供的版本。
error-mod-type-load-failed = 模组 "{ $mod }"：加载 "{ $assembly }" 中的类型时出错：{ $error }
error-mod-cache-not-physical = `{ $path }` 不在物理文件系统上，无法从该位置加载模组程序集。
error-mod-load-resources-failed = 加载目录 "{ $path }" 中的资源失败：{ $error }
error-mod-content-empty = 该文件没有描述任何内容。
error-mod-load-content-failed = 加载 "{ $file }" 失败：{ $error }
warning-mod-duplicate-assembly = 程序集 "{ $assembly }" 同时由模组 "{ $existing }" 和模组 "{ $mod }" 提供；未声明依赖的模组将继续使用第一个。
