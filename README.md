# EvoSwarm

EvoSwarm is a tower defense game built with C# and Unity. After each wave, enemies adapt to your defenses by changing their traits and routes. The game uses 3D models on a flat grid for a 2.5D view.

## Getting started

1. Clone this repository or download and extract the source archive.
2. In Unity Hub, open the project folder containing `Assets`, `Packages`, and `ProjectSettings` with **Unity 6000.6.7f1**.
3. Open `Assets/EvoSwarm/Scenes/Main.unity`. If the scene or materials are missing, run the first setup command in the **EvoSwarm** menu. The editor menu labels are in Russian.
4. Press **Play**. To build a Windows executable, choose **File → Build Profiles → Windows → Build**.

To start from a fresh Unity template instead, create a **Universal 3D** project named `EvoSwarm`, close Unity, and merge the `Assets` and `Research` folders into it. Setup generates the scene and materials automatically. Use a new project for this workflow because setup replaces the build scene list.

## Game modes

- **Play** — Defend against 15 waves or play in endless mode. Starting at wave 6, every third endless wave has a special modifier such as haste, giants, a horde, or extra rewards. Towers can reach level 5, and more leaders appear over time.
- **Versus models** — Compete against up to four models on the same maps. Each model waits for you to start the wave. The final standings include all participants.
- **Model tournament** — Run up to six models on 1–10 maps. Select a participant’s card to watch it play. Results are saved to `evoswarm_tournament.csv`.
- **Watch the AI** — Watch the selected model play and inspect its decisions.

Before each game, choose the difficulty, swarm strategy, map size, and number of crossings. The interface supports Russian, English, and Armenian (`Scripts/View/Loc.cs`). The map seed determines the visual theme, which can be meadow, autumn, winter, or twilight (`Scripts/View/Theme.cs`).

## Swarm strategies

Between waves, the swarm learns from the previous battle and simulates attacks against a copy of your defense. You can choose how it learns.

| Swarm mind | Algorithm |
|---|---|
| Evolution | A genetic algorithm selects parents, combines their traits, and mutates the offspring. |
| Statistician | The cross-entropy method shifts the distribution of genes toward the best-performing quarter of the population. |
| Scout | Multi-armed bandits use Thompson sampling to explore enemy types, routes, trait priorities, and caution levels independently. |
| Strategist | Simulated annealing searches for a wave composition that maximizes the predicted breakthrough rate, then tests it in simulated combat. |

All four strategies use the same health budget, number of simulated battles, and diversity constraints. See `Core/SwarmMind.cs`, `Core/Evolution.cs`, and `Core/Minds.cs`.

## AI thoughts

The bottom panel shows all ten actions, their scores, and the selected move. PPO reports action probabilities, DQN estimates future rewards, Neuroevolution displays network outputs, and Planner predicts the breakthrough rate after each move. Circles on the map show where the model would place each tower.

The panel explains decisions using occlusion. It groups network inputs into 13 topics, including gold, the forecast, towers, and swarm routes. For each topic, the game replaces its inputs with their average values and measures how much the chosen action’s lead over the next best option shrinks. The panel shows the three most influential topics. This explains what influenced the decision without establishing whether the move was good.

Press **Q** for **Advice** to see what DQN would do in your game. At 1× speed, the AI pauses longer between moves so you can read the explanations. Press **M** to hide the panel.

## Maps and enemies

Maps measure 15×11, 19×13, or 25×17 cells. A river or mountain ridge divides the map, with **two to five crossings** in the form of bridges, passes, and tunnels. Choose the size and crossing count in the menu or select **Random** to let the map seed determine them. The seed also determines the barrier type.

Large maps provide 45% more gold and small maps 25% less to keep difficulty comparable. Each map has two portals. The game checks every construction order to prevent you from building on a crossing or cutting it off with walls. Hills increase tower range by 20%. You cannot build near the portals or the base.

| Enemy | First wave | Behavior |
|---|---:|---|
| Crawler | 1 | Standard ground enemy. |
| Flyer | 3 | Flies over walls and rivers. Mortars cannot hit it. |
| Digger | 5 | Tunnels under walls and towers at 1/2.2 of normal speed. Takes a detour if it is faster. |
| Splitter | 7 | Splits into two fast offspring when killed. |
| Healer | 9 | Restores 5% of nearby enemies’ health every second. |

Enemies are invulnerable inside tunnels. Enemy type, crossing, and portal are inherited traits, so the swarm can discover weak spots. Each unlocked special type accounts for 10–30% of a wave. With two, three, four, or five crossings, a single crossing can carry at most 65%, 60%, 50%, or 45% of the wave, respectively. The swarm redistributes whenever you build.

## Controls

| Key or input | Action |
|---|---|
| 1–5 | Select a tower or wall |
| Left click | Build or select |
| Right click or Esc | Cancel |
| Space | Start the wave |
| U, X, T | Upgrade, sell, or change targeting |
| H, P | Toggle the danger map or swarm routes |
| Q, M | Ask for advice or toggle AI thoughts |
| WASD, mouse wheel | Move or zoom the camera |

## Project structure

The game logic in [Assets/EvoSwarm/Scripts/Core](Assets/EvoSwarm/Scripts/Core) runs in plain C# independently of Unity.

| File | Responsibility |
|---|---|
| `Pathfinder.cs` | Dijkstra’s algorithm, A*, binary heap, and breadth-first search |
| `World.cs` | Combat simulation with a fixed 1/30-second time step |
| `GameMap.cs` | Map generation, crossings, and building restrictions |
| `Genome.cs` | Enemy genes and their conversion into combat stats |
| `SwarmMind.cs`, `Evolution.cs`, `Minds.cs` | Four swarm strategies |
| `Thought.cs` | Model decision explanations |
| `Features.cs`, `NeuralNet.cs` | Feature extraction and neural network inference |
| `GameSession.cs` | Campaign rules and dynamic difficulty adjustment |
| `Agent.cs` | Neural defender |
| `Contenders.cs` | All defender models, including Planner |
| `Tournament.cs` | Tournament rules |
| `Planner.cs` | Placement for bots and agents based on predicted enemy traffic |
| `Bot.cs` | Rule-based defenders |
| `Defs.cs` | Game balance parameters |

[Scripts/View](Assets/EvoSwarm/Scripts/View) handles graphics, sound, and the interface. The screens in `MenuUi`, `HudUi`, `ThoughtUi`, `CupUi`, and `EndUi` use components from `UiKit`. The Rubik font and its OFL license are in `Resources/EvoSwarm/Fonts`. Armenian text uses a system font.

[Scripts/PostFx](Assets/EvoSwarm/Scripts/PostFx) handles URP bloom and color grading. [Scripts/Editor](Assets/EvoSwarm/Scripts/Editor) handles initial setup. [Research](Research) contains the simulator, training scripts, datasets, and figures.

## Mathematics

**Pathfinding.** The edge cost is `w(u,v) = |uv| · k · (1 + 2.5 · λ · danger(v))`. Here, λ represents enemy caution, and danger is the total tower damage per second at the cell divided by 40. The multiplier k is 2.2 for a Digger moving under a building and 1 otherwise. Dijkstra’s algorithm builds direction fields from the base and each crossing for every movement type and caution level. The game computes fields on demand and caches them until the next construction. A* verifies routes using an octile heuristic. Each edge costs at least its length, so the heuristic is admissible. Breadth-first search checks that all crossings remain open.

**Genetic algorithm.** Six genes form a point on a simplex. Their budget shares are nonnegative and sum to 1. The seventh gene is caution (λ). Three discrete genes determine enemy type, route (a specific crossing or the shortest path), and portal. Fitness equals the fraction of the route completed plus 1 for reaching the base. Tournament selection uses three candidates. Crossover takes a convex combination of continuous genes and inherits each discrete gene from a randomly chosen parent. Gaussian mutation (σ = 0.1) is followed by projection onto the simplex. Discrete mutations replace a gene at random. The two best individuals survive, and about 5% of each generation are random newcomers. Between waves, several generations attack a copy of the player’s defense.

**Breakthrough forecast.** A 23–40–20–1 multilayer perceptron uses tanh hidden layers, a sigmoid output, cross-entropy loss, and Adam. The handwritten backpropagation implementation was checked against numerical derivatives. The network predicts the fraction of enemies that will reach the base. The difficulty controller uses this prediction to adjust wave strength.

**Defender models.** The state contains 39 values. The ten actions cover four tower types, a wall, four upgrades, and starting the wave. All models rely on the shared `Planner` class for placement, which limits what they can learn about positioning. The reward is 1/15 per wave, minus lives lost divided by 20, plus 1 for victory. Each network trained for 15 minutes on the same computer.

| Model | Decision method |
|---|---|
| PPO | Clipped policy gradient with a critic and generalized advantage estimation. A 39–64–32–10 network outputs action probabilities. |
| DQN | The same architecture estimates future rewards for each action. Double DQN uses a replay buffer of 250,000 moves and five-step returns. |
| Neuroevolution | A gradient-free evolution strategy trains a 39–24–10 network using 20 pairs of weight perturbations per generation, weighted by rank. |
| Planner | Tests each action on a copy of the defense and maximizes the predicted reduction in breakthroughs per unit of gold. Requires no training. |
| Maze builder, Balanced | Simple rules with some randomness. |
| Novice | Chooses randomly among available actions. |

## Results

**Main hypothesis.** With equal enemy budgets, bots won 61% of games against evolving enemies, 80% against random enemies, and 93% against identical enemies. Each group used the same 800 map and bot combinations. McNemar’s test comparing the first two groups gave p < 0.001.

**Open flank.** On 120 maps, 12 towers covered all but one crossing. The share of the swarm taking the open route rose from 43% initially to 79% after two generations and 86% by the end. This experiment disabled the per-crossing cap used in the game.

**Breakthrough forecast.** Mean absolute error on held-out games was 3.9 percentage points (R² = 0.88), compared with 6.3 for linear regression and 4.0 for gradient boosting.

### Defender tournament

Win rates on 200 new maps per difficulty level and average rank across the tournament:

| Model | Easy | Normal | Hard | Mean rank |
|---|---:|---:|---:|---:|
| Neuroevolution | 100% | 96.5% | 82% | 2.56 |
| DQN | 100% | 99.5% | 92% | 2.60 |
| Planner | 99.5% | 89% | 71% | 2.83 |
| PPO | 100% | 96% | 70% | 3.00 |
| Maze builder | 96.5% | 50.5% | 12.5% | 5.04 |
| Balanced | 97% | 24.5% | 2.5% | 5.46 |
| Novice | 60% | 7% | 0.5% | 6.50 |

The Friedman test gave p < 0.001. With a Nemenyi critical difference of 0.37 ranks, the difference between Neuroevolution and DQN was statistically insignificant. Both significantly outperformed PPO. DQN won most often on Hard. On that difficulty, Neuroevolution performed better on large maps than on small ones (88% vs. 66%), while Planner showed the opposite pattern (58% vs. 81%).

### Defenders against swarm strategies

Defender win rates on the same 200 maps at Hard difficulty:

| Model | Evolution | Statistician | Scout | Strategist |
|---|---:|---:|---:|---:|
| DQN | 88.5% | 88% | 99.5% | 70.5% |
| Neuroevolution | 79% | 73.5% | 99% | 35% |
| Planner | 70% | 63% | 90% | 58.5% |
| PPO | 73.5% | 70.5% | 95.5% | 41% |
| Maze builder | 19% | 16.5% | 31.5% | 11% |

As a zero-sum matrix game, this table has a saddle point at DQN for the defender and Strategist for the swarm. The value is 70.5%, with an approximate 95% confidence interval of ±6.5 percentage points.

All networks trained only against Evolution. Against Strategist, Neuroevolution lost more than half its wins, PPO nearly half, and Planner about one sixth. The difference was smaller for rule-based bots. Across 800 games, they won 61% against Evolution, 60% against Statistician, 63% against Scout, and 55% against Strategist.

### Performance and limitations

- **Speed.** A* expanded 47 cells on average, compared with 256 for a full traversal. Network inference was 80–100 times faster than simulating a wave.
- **Endless mode.** DQN trained only on the campaign. Across 60 games per difficulty, it reached a median of 28 waves on Easy, 23 on Normal, and 21 on Hard. Beyond wave 15, forecast error ranged from 3.3 to 5.7 percentage points, even though training included no such waves.
- **Enemy types.** Healers posed the greatest threat. In large waves, 21% of Healers reached the base, compared with 2–6% for other types across 90 games.

The networks trained before Diggers could tunnel under towers. In 500 games with the new rule, forecast error remained at 3.7 percentage points, and tournament win rates changed by at most 4 percentage points. The team kept the existing weights. All tables except the forecast accuracy comparison use the new rule.

All conclusions come from simulated defenders. Human players may respond differently. Each network trained once, so variation between training runs may explain some differences. The game saves human playthrough data to `evoswarm_log.csv` and prints its location in the Unity console.

## Reproducing the experiments

Install .NET SDK 8 and Python with NumPy, pandas, SciPy, scikit-learn, and Matplotlib. Run the following commands from the `Research` directory.

```
dotnet build Simulator -c Release -o sim
dotnet sim/Simulator.dll test
dotnet sim/Simulator.dll dataset data/dataset.csv 4000
python train.py
dotnet sim/Simulator.dll compare data/compare.csv 800
dotnet sim/Simulator.dll ga data/ga.csv
dotnet sim/Simulator.dll flank data/flank.csv
dotnet sim/Simulator.dll kinds data/kinds.csv 90
dotnet sim/Simulator.dll rl 15 data/rl_log.csv
dotnet sim/Simulator.dll dqn 15 data/dqn_log.csv
dotnet sim/Simulator.dll es 15 data/es_log.csv
dotnet sim/Simulator.dll cup data/agent.csv 200
dotnet sim/Simulator.dll typical 150
dotnet sim/Simulator.dll minds data/minds.csv 800
dotnet sim/Simulator.dll matrix data/matrix.csv 200
dotnet sim/Simulator.dll endless 60
python analyze.py
```

Each model trains for 15 minutes. A different computer may produce slightly different final weights.

## Custom models

Place a prefab in `Assets/EvoSwarm/Resources/EvoSwarm/Models` to replace the corresponding built-in model. Supported names include `Ballista1` through `Ballista3`, `Mortar1`, `Frost1`, `Tesla1`, `Wall1`, `Rock`, and `Base`.
