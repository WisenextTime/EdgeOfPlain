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

#skirmish room
room-title = Custom Skirmish
room-back = < Back
room-subtitle-single = Single Player · Lobby
room-subtitle-host = Host · { $address }:{ $port }
room-subtitle-client = Client · { $address }:{ $port }
room-state-lobby = Lobby
room-state-loading = Loading Map
room-state-running = Running
room-state-sync = Synchronizing
room-player-count = Players { $count }/{ $max }
room-checksum = Checksum: { $checksum }
room-checksum-tooltip = Server Checksum: { $checksum }
room-players-header = Players & Teams
room-col-player = Player
room-col-faction = Faction
room-faction-none = None
room-col-type = Type
room-col-team = Team
room-col-role = Role
room-kind-human = Human
room-kind-ai = AI
room-team-label = Team { $team }
room-team-unassigned = None
room-role-host = Host
room-role-player = Player
room-role-ai = Bot
room-add-ai = + Add AI
room-shuffle-teams = Shuffle
room-map-header = Map Selection
room-map-empty = No Maps Found
room-map-meta = Size: { $width }×{ $height } · { $id }
room-rules-header = Match Rules
room-rule-max-players = Max Players
room-rule-mode = Room Mode
room-rule-lock-teams = Lock Teams
room-rule-lock-teams-tooltip = Prevent changing team assignments in the lobby
room-rule-auto-balance = Auto-Balance AI
room-rule-auto-balance-tooltip = Assign newly added AI to the team with fewer players
room-rule-fog-of-war = Fog of War
room-rule-fog-of-war-tooltip = Hide enemy units outside vision and shroud unexplored terrain
room-rule-sandbox-mode = War Sandbox
room-rule-sandbox-mode-tooltip = Single player only: spawn/delete units and toggle fog live (fog defaults off)
room-mode-single = Local Skirmish
room-mode-sandbox = War Sandbox
room-mode-host = Multiplayer Host
room-mode-client = Multiplayer Client
room-leave = Leave Room
room-start = Start Match
room-status-ready = [System] Room ready. Waiting for host to start...
room-status-ai-added = [System] Added AI: { $name }
room-status-room-full = [System] Room is full ({ $max }).
room-status-teams-shuffled = [System] Teams shuffled.
room-status-loading = [System] Loading map, preparing match...
room-status-error = [System] Error: { $message }
room-status-disconnected = [System] Disconnected: { $reason }
