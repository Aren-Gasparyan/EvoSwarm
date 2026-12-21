"""Графики и статистика для отчёта. Читает data/*.csv, пишет figures/*.png и data/summary.json."""
import json
from pathlib import Path
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.colors import LinearSegmentedColormap
import numpy as np
import pandas as pd
from scipy import stats
from scipy.optimize import linprog

H = Path(__file__).parent
D, F = H / "data", H / "figures"
F.mkdir(exist_ok=True)
INK, MUTED, GRID = "#191919", "#666666", "#e6e6e6"
BLUE, ORANGE, AQUA, YELLOW = "#257de0", "#f47230", "#00b894", "#f2a600"
REST = "#b9bec6"
plt.rcParams.update({"font.family": "DejaVu Sans", "font.size": 11, "text.color": INK, "axes.labelcolor": MUTED,
                     "xtick.color": MUTED, "ytick.color": MUTED, "axes.edgecolor": GRID, "axes.spines.top": False,
                     "axes.spines.right": False, "axes.grid": True, "grid.color": GRID, "axes.axisbelow": True,
                     "axes.titlesize": 13, "axes.titleweight": "bold", "axes.titlelocation": "left", "figure.dpi": 100, "savefig.dpi": 170})
summary = {}
save = lambda fig, n: (fig.savefig(F / n, bbox_inches="tight", facecolor="white"), plt.close(fig))


def wilson(k, n, z=1.96):
    p = k / n
    c, h = (p + z * z / 2 / n) / (1 + z * z / n), z * np.sqrt(p * (1 - p) / n + z * z / 4 / n / n) / (1 + z * z / n)
    return c - h, c + h


def winbars(ax, names, k, n, colors):
    for i, (a, b) in enumerate(zip(k, n)):
        lo, hi = wilson(a, b)
        ax.bar(i, 100 * a / b, .55, color=colors[i])
        ax.plot([i, i], [100 * lo, 100 * hi], color=INK, lw=1.4)
        ax.text(i, 100 * hi + 2, f"{100 * a / b:.0f}%", ha="center", color=INK, fontweight="bold")
    ax.set_xticks(range(len(names)), names, color=INK)
    ax.set_ylim(0, 112); ax.set_yticks([0, 25, 50, 75, 100]); ax.grid(axis="x", visible=False)


# 1. Главная гипотеза
c = pd.read_csv(D / "compare.csv")
g = c.groupby(["game", "mode"]).agg(won=("won", "max"), waves=("wave", "max")).unstack()
won, waves = g["won"], g["waves"]
n = len(won)
b01, b10 = int(((won.Evolved == 1) & (won.Random == 0)).sum()), int(((won.Evolved == 0) & (won.Random == 1)).sum())
p_mc = stats.binomtest(b10, b01 + b10, .5).pvalue
w = stats.wilcoxon(waves.Evolved, waves.Random)
rng = np.random.default_rng(0)
diff = (waves.Random - waves.Evolved).to_numpy()
boot = np.array([rng.choice(diff, n).mean() for _ in range(5000)])
summary["hypothesis"] = dict(games=n, win={m: float(won[m].mean()) for m in won}, waves={m: float(waves[m].mean()) for m in waves},
                             mcnemar_p=float(p_mc), discordant=[b01, b10], wilcoxon_p=float(w.pvalue), waves_diff=float(diff.mean()), waves_diff_ci=np.percentile(boot, [2.5, 97.5]).tolist())
fig, ax = plt.subplots(figsize=(7, 4.2))
winbars(ax, ["Эволюция", "Случайные", "Одинаковые"], [won[m].sum() for m in ("Evolved", "Random", "Uniform")], [n] * 3, [ORANGE, REST, REST])
ax.set_ylabel("Партии, выигранные ботом, %")
ax.set_title("Эволюционирующий рой опаснее при том же бюджете")
ax.text(0, -.17, f"{n} партий на группу: одни и те же карты и боты. Чёрные отрезки — 95% доверительный интервал.", transform=ax.transAxes, color=MUTED, fontsize=9.5)
save(fig, "1_hypothesis.png")

# 2. Генетический алгоритм
ga = pd.read_csv(D / "ga.csv")
fig, (a, b) = plt.subplots(1, 2, figsize=(14.5, 4.4), gridspec_kw={"width_ratios": [1, 1.2], "wspace": .52})
cols = dict(zip(["Тесла", "Баллисты", "Смешанная", "Мортиры"], [BLUE, ORANGE, AQUA, YELLOW]))
ends = {}
for l, col in cols.items():
    m = ga[ga.layout == l].groupby("gen").fitness.agg(["mean", "sem"])
    a.plot(m.index, m["mean"], color=col, lw=2, label=l)
    a.fill_between(m.index, m["mean"] - 1.96 * m["sem"], m["mean"] + 1.96 * m["sem"], color=col, alpha=.15, lw=0)
    ends[l] = m["mean"].iloc[-3:].mean()
ys = sorted(ends.items(), key=lambda x: x[1]); last = -9
for l, y in ys:
    last = max(y, last + .09)
    a.text(41, last, l, va="center", color=INK, fontsize=10)
a.set_xlim(0, 40); a.set_ylim(0, 1.25); a.set_xlabel("Поколение"); a.set_ylabel("Средняя приспособленность (0…2)")
a.set_title("Рой находит слабые места любой обороны"); a.legend(frameon=False, ncol=2, fontsize=9, loc="lower right", bbox_to_anchor=(1, 0))
names = ["health", "speed", "res_kinetic", "res_fire", "res_cold", "res_electric"]
ru = ["Здоровье", "Скорость", "Броня", "Огне-\nстойкость", "Морозо-\nстойкость", "Изоляция"]
order = ["Баллисты", "Мортиры", "Тесла", "Смешанная"]
M = ga[ga.gen >= 31].groupby("layout")[names].mean().loc[order] * 100
b.imshow(M, cmap=LinearSegmentedColormap.from_list("s", ["#f3f8fe", "#9cc5f5", BLUE, "#134a8c"]), vmin=0, vmax=50, aspect="auto")
for i in range(4):
    for j in range(6): b.text(j, i, f"{M.iloc[i, j]:.0f}%", ha="center", va="center", color="white" if M.iloc[i, j] > 24 else INK)
b.set_xticks(range(6), ru, color=INK, fontsize=9.5); b.set_yticks(range(4), order, color=INK); b.grid(False)
b.set_xticks(np.arange(-.5, 6), minor=True); b.set_yticks(np.arange(-.5, 4), minor=True); b.grid(which="minor", color="white", lw=2); b.tick_params(which="both", length=0)
for s in b.spines.values(): s.set_visible(False)
b.set_title("Куда уходит бюджет: поколения 31–40 (старт: по 17%)")
save(fig, "2_evolution.png")
summary["ga"] = {"start": ga[ga.gen == 0].groupby("layout").fitness.mean().round(3).to_dict(), "end": ga[ga.gen >= 31].groupby("layout").fitness.mean().round(3).to_dict(), "genes": M.round(1).T.to_dict()}

# 3. Нейросеть-предсказатель
met = json.loads((D / "metrics.json").read_text()); cur = pd.read_csv(D / "learning_curve.csv"); t = pd.read_csv(D / "test_predictions.csv")
fig, (a, b, q) = plt.subplots(1, 3, figsize=(16, 4.4), gridspec_kw={"wspace": .32})
a.plot(cur.epoch + 1, cur.train, color=BLUE, lw=2, label="Обучение"); a.plot(cur.epoch + 1, cur.val, color=ORANGE, lw=2, label="Проверка")
a.set_xlabel("Эпоха"); a.set_ylabel("Перекрёстная энтропия"); a.legend(frameon=False); a.set_title("Обучение идёт без переобучения")
t["bin"] = pd.cut(t.p, np.linspace(0, 1, 11)); k = t.groupby("bin", observed=True).agg(p=("p", "mean"), y=("y", "mean"), lo=("y", lambda v: v.quantile(.1)), hi=("y", lambda v: v.quantile(.9)))
b.plot([0, 100], [0, 100], color=REST, lw=1.4, ls="--"); b.fill_between(100 * k.p, 100 * k.lo, 100 * k.hi, color=BLUE, alpha=.14, lw=0)
b.plot(100 * k.p, 100 * k.y, color=BLUE, lw=2, marker="o", ms=7); b.set_xlabel("Прогноз прорыва, %"); b.set_ylabel("Прорвалось на деле, %"); b.set_title("Прогноз совпадает с фактом в среднем")
b.text(4, 92, "полоса: 80% волн", color=MUTED, fontsize=9.5)
mm = [(x, v["MAE"] * 100) for x, v in met["models"].items()][::-1]
q.barh([x for x, _ in mm], [v for _, v in mm], .55, color=[BLUE if x == "Нейросеть" else REST for x, _ in mm])
for i, (_, v) in enumerate(mm): q.text(v + .5, i, f"{v:.1f}", va="center", fontweight="bold")
q.grid(axis="y", visible=False); q.tick_params(axis="y", colors=INK); q.set_xlabel("Средняя ошибка на тесте, п. п."); q.set_xlim(0, 36); q.set_title("Сравнение моделей")
save(fig, "3_network.png")

imp = pd.Series(met["importance"]).sort_values().tail(8) * 100
RU = dict(log_ratio="Урон / здоровье (лог.)", weak_share="Доля «проходимых» врагов", log_hp="Здоровье врагов", speed="Скорость", path_len="Длина пути", exp_kinetic="Огонь баллист", exp_fire="Огонь мортир",
          exp_cold="Холод", exp_electric="Молнии", slow_cover="Замедление на пути", count="Число врагов", hp_cv="Разброс здоровья", caution="Осторожность", elite="Вожак", res_kinetic="Броня", res_fire="Огнестойкость", res_cold="Морозостойкость", res_electric="Изоляция",
          flyers="Доля летунов", diggers="Доля землекопов", splitters="Доля двойняков", healers="Доля лекарей", log_ratio_min="Самый живучий враг (лог.)")
fig, a = plt.subplots(figsize=(7, 4)); a.barh([RU[i] for i in imp.index], imp, .55, color=BLUE); a.grid(axis="y", visible=False); a.tick_params(axis="y", colors=INK)
for i, v in enumerate(imp): a.text(v + imp.max() * .015, i, f"{v:.1f}", va="center")
a.set_xlabel("Рост ошибки, если перемешать признак, п. п."); a.set_title("На что смотрит нейросеть"); save(fig, "4_importance.png")

# 4. Открытый фланг
fl = pd.read_csv(D / "flank.csv"); z = fl.groupby("gen").open_share
m, e = 100 * z.mean(), 196 * z.sem()
fig, a = plt.subplots(figsize=(7, 4.2))
a.plot(m.index, m, color=ORANGE, lw=2); a.fill_between(m.index, m - e, m + e, color=ORANGE, alpha=.18, lw=0)
a.axhline(m.iloc[0], color=REST, lw=1.4, ls="--"); a.text(24.8, m.iloc[0] - 6, "до эволюции", ha="right", color=MUTED, fontsize=10)
a.text(0.5, m.iloc[0] + 3, f"{m.iloc[0]:.0f}%", fontweight="bold"); a.text(24.8, m.iloc[-1] + 5, f"{m.iloc[-1]:.0f}%", ha="right", fontweight="bold")
a.set_ylim(0, 100); a.set_xlim(0, 25); a.set_xlabel("Поколение"); a.set_ylabel("Доля роя через открытый переход, %"); a.set_title("Рой находит незащищённый фланг за пару поколений")
a.text(0, -.2, f"{fl.run.nunique()} карт, 12 башен прикрывают все переходы, кроме одного. Полоса — 95% доверительный интервал.", transform=a.transAxes, color=MUTED, fontsize=9.5)
save(fig, "6_flank.png"); summary["flank"] = dict(start=float(m.iloc[0]), gen2=float(m.iloc[2]), end=float(m.iloc[-1]), maps=int(fl.run.nunique()))

# 5. Как учились модели и чему научились
NAMES = dict(Ppo="PPO", Dqn="DQN", Evolved="Нейроэволюция", Lookahead="Расчётчик", Maze="Лабиринт", Balanced="Баланс", Novice="Новичок")
cup = pd.read_csv(D / "agent.csv"); DD = ["Easy", "Normal", "Hard"]
fig, (a, b) = plt.subplots(1, 2, figsize=(14, 4.8), gridspec_kw={"width_ratios": [1.15, 1], "wspace": .38})
for name, file, col in [("PPO", "rl_log", BLUE), ("DQN", "dqn_log", ORANGE), ("Нейроэволюция", "es_log", AQUA)]:
    q = pd.read_csv(D / f"{file}.csv"); t = 15 * (np.arange(len(q)) + 1) / len(q)
    a.plot(t, 100 * q.win.rolling(max(3, len(q) // 25), min_periods=1).mean(), color=col, lw=2, label=name + f", {int(q.games.max()) / 1000:.1f}".replace(".", ",") + " тыс. партий")
    summary.setdefault("training", {})[name] = dict(games=int(q.games.max()), last=float(q.win.tail(max(3, len(q) // 10)).mean()))
a.set_ylim(0, 105); a.set_xlim(0, 15); a.set_xlabel("Минуты обучения"); a.set_ylabel("Победы в учебных партиях, %"); a.set_title("Три способа научиться играть за 15 минут")
a.legend(frameon=False, loc="lower right", fontsize=10)
win = cup.groupby(["model", "difficulty"]).won.mean().unstack()[DD] * 100
win = win.loc[cup.groupby("model").points.mean().sort_values(ascending=False).index]
cm = LinearSegmentedColormap.from_list("b", ["#f2f7fe", BLUE])
b.imshow(win, cmap=cm, vmin=0, vmax=115, aspect="auto")
for y in range(len(win)):
    for x in range(3): b.text(x, y, f"{win.iloc[y, x]:.0f}%", ha="center", va="center", color="white" if win.iloc[y, x] > 62 else INK, fontsize=11)
b.set_xticks(range(3), ["Лёгкая", "Обычная", "Сложная"], color=INK); b.set_yticks(range(len(win)), [NAMES[m] for m in win.index], color=INK)
b.set_xticks(np.arange(4) - .5, minor=True); b.set_yticks(np.arange(len(win) + 1) - .5, minor=True); b.grid(False); b.grid(which="minor", color="white", lw=2.5); b.tick_params(which="both", length=0)
for sp in b.spines.values(): sp.set_visible(False)
b.set_title(f"Победы на новых картах, по {cup.seed.nunique()} партий")
save(fig, "5_agent.png")
summary["cup"] = win.round(1).to_dict("index")

# 6. Турнир: значимы ли различия. Критерий Фридмана и критическая разность Немени по средним местам.
pts = cup.pivot_table(index=["difficulty", "seed"], columns="model", values="points")
rank = pts.rank(axis=1, ascending=False).mean().sort_values()
k, N = pts.shape[1], len(pts)
q05 = {3: 2.343, 4: 2.569, 5: 2.728, 6: 2.850, 7: 2.949}[k]
cd = q05 * np.sqrt(k * (k + 1) / (6 * N))
fr = stats.friedmanchisquare(*[pts[m] for m in pts])
fig, a = plt.subplots(figsize=(8, 4.2))
for y, (m, r) in enumerate(rank.items()):
    a.plot([r - cd / 2, r + cd / 2], [y, y], color=REST, lw=7, solid_capstyle="round"); a.plot(r, y, "o", color=BLUE if m in ("Ppo", "Dqn", "Evolved", "Lookahead") else MUTED, ms=9)
    a.text(r + cd / 2 + .12, y, f"{r:.2f}", va="center", color=INK)
a.set_yticks(range(k), [NAMES[m] for m in rank.index], color=INK); a.invert_yaxis(); a.set_xlim(.5, k + .6); a.set_xlabel("Среднее место (1 — лучшее)"); a.grid(axis="y", visible=False)
a.set_title("Кто лучше защищается"); a.text(0, -.24, f"{cup.seed.nunique()} карт на трёх сложностях. Полосы шириной в критическую разность Немени: если они не пересекаются, различие значимо (5%).", transform=a.transAxes, color=MUTED, fontsize=9.5)
save(fig, "7_tournament.png")
summary["ranks"] = dict(mean={m: float(r) for m, r in rank.items()}, cd=float(cd), friedman_p=float(fr.pvalue), maps=N)
summary["by_map"] = {f"{z}": {NAMES[m]: float(v) for m, v in g.groupby("model").won.mean().items()} for z, g in cup[cup.difficulty == "Hard"].groupby("size")}
summary["by_lanes"] = {int(z): {NAMES[m]: float(v) for m, v in g.groupby("model").won.mean().items()} for z, g in cup[cup.difficulty == "Hard"].groupby("lanes")}

# 7. Игра двух разумов: платёжная матрица и равновесие Нэша.
MINDS = dict(Evolution="Эволюция", Statistician="Статистик", Scout="Разведчик", Strategist="Стратег")
mx = pd.read_csv(D / "matrix.csv")
M = mx.groupby(["model", "mind"]).won.mean().unstack()[list(MINDS)] * 100
M = M.loc[M.mean(axis=1).sort_values(ascending=False).index]


def equilibrium(A):
    """Смешанные стратегии антагонистической игры: игрок максимизирует, рой минимизирует. Две задачи линейного программирования."""
    m, n = A.shape
    r = linprog(np.r_[np.zeros(m), -1], A_ub=np.c_[-A.T, np.ones(n)], b_ub=np.zeros(n), A_eq=[np.r_[np.ones(m), 0]], b_eq=[1], bounds=[(0, None)] * m + [(None, None)])
    q = linprog(np.r_[np.zeros(n), 1], A_ub=np.c_[A, -np.ones(m)], b_ub=np.zeros(m), A_eq=[np.r_[np.ones(n), 0]], b_eq=[1], bounds=[(0, None)] * n + [(None, None)])
    return r.x[:m], q.x[:n], r.x[m]


px, py, value = equilibrium(M.to_numpy())
fig, a = plt.subplots(figsize=(9, 4.6))
a.imshow(M, cmap=cm, vmin=0, vmax=115, aspect="auto")
for y in range(len(M)):
    for x in range(M.shape[1]): a.text(x, y, f"{int(M.iloc[y, x] + .5)}%", ha="center", va="center", color="white" if M.iloc[y, x] > 62 else INK, fontsize=12)
a.set_xticks(range(M.shape[1]), [MINDS[m] for m in M], color=INK); a.set_yticks(range(len(M)), [NAMES[m] for m in M.index], color=INK)
a.set_xticks(np.arange(M.shape[1] + 1) - .5, minor=True); a.set_yticks(np.arange(len(M) + 1) - .5, minor=True); a.grid(False); a.grid(which="minor", color="white", lw=2.5); a.tick_params(which="both", length=0)
for sp in a.spines.values(): sp.set_visible(False)
a.set_title("Победы моделей против каждого разума роя"); a.text(0, -.2, f"Сложная игра, {mx.seed.nunique()} общих карт на клетку. 95% доверительный интервал — не шире ±{196 * np.sqrt(.25 / mx.seed.nunique()):.0f} п. п.", transform=a.transAxes, color=MUTED, fontsize=9.5)
save(fig, "8_minds.png")
md = pd.read_csv(D / "minds.csv")
summary["minds"] = dict(bots={m: float(v) for m, v in md.groupby("mind").won.mean().items()}, games=int(md.game.nunique()), matrix=M.round(1).to_dict("index"),
                        player={NAMES[m]: round(float(v), 3) for m, v in zip(M.index, px)}, swarm={MINDS[m]: round(float(v), 3) for m, v in zip(M, py)}, value=float(value))

(D / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1))
print(json.dumps(summary, ensure_ascii=False, indent=1))
