"""Обучение нейросети-предсказателя: какая доля волны прорвётся через оборону.

Сеть и обратное распространение ошибки написаны вручную на numpy (оптимизатор Adam).
Выборка делится по партиям, а не по строкам: волны одной партии похожи,
и при построчном делении тест «подглядывал» бы в обучающую выборку.
"""
import json
import numpy as np
import pandas as pd
from pathlib import Path
from sklearn.ensemble import HistGradientBoostingRegressor
from sklearn.linear_model import LinearRegression

HERE = Path(__file__).parent
OUT = HERE.parent / "Assets/EvoSwarm/Resources/EvoSwarm/network.txt"
SIZES = [23, 40, 20, 1]


class MLP:
    def __init__(self, sizes, rng):
        self.W = [rng.normal(0, np.sqrt(1 / a), (b, a)) for a, b in zip(sizes, sizes[1:])]
        self.b = [np.zeros(b) for b in sizes[1:]]

    def forward(self, X):
        acts = [X]
        for i, (W, b) in enumerate(zip(self.W, self.b)):
            z = acts[-1] @ W.T + b
            acts.append(1 / (1 + np.exp(-z)) if i == len(self.W) - 1 else np.tanh(z))
        return acts

    def predict(self, X):
        return self.forward(X)[-1][:, 0]

    def loss(self, X, y):
        p = np.clip(self.predict(X), 1e-7, 1 - 1e-7)
        return -np.mean(y * np.log(p) + (1 - y) * np.log(1 - p))

    def grads(self, X, y):
        acts = self.forward(X)
        # Перекрёстная энтропия с сигмоидой: dL/dz = p - y.
        delta = (acts[-1] - y[:, None]) / len(X)
        gW, gb = [None] * len(self.W), [None] * len(self.W)
        for i in reversed(range(len(self.W))):
            gW[i], gb[i] = delta.T @ acts[i], delta.sum(0)
            if i:
                delta = (delta @ self.W[i]) * (1 - acts[i] ** 2)
        return gW + gb


def check_gradient(rng):
    """Сверка обратного распространения с численной производной."""
    net = MLP([5, 4, 3, 1], rng)
    X, y = rng.normal(size=(20, 5)), rng.random(20)
    params, g = net.W + net.b, net.grads(X, y)
    worst = 0
    for p, gp in zip(params, g):
        for i in np.ndindex(p.shape):
            old, e = p[i], 1e-6
            p[i] = old + e; up = net.loss(X, y)
            p[i] = old - e; dn = net.loss(X, y)
            p[i] = old
            worst = max(worst, abs((up - dn) / (2 * e) - gp[i]))
    return worst


def metrics(y, p):
    p = np.clip(p, 0, 1)
    return dict(MAE=float(np.mean(abs(y - p))), RMSE=float(np.sqrt(np.mean((y - p) ** 2))),
                R2=float(1 - np.sum((y - p) ** 2) / np.sum((y - y.mean()) ** 2)))


def main():
    rng = np.random.default_rng(0)
    err = check_gradient(rng)
    assert err < 1e-6, err
    print(f"проверка градиента: максимальная ошибка {err:.1e}")

    df = pd.read_csv(HERE / "data/dataset.csv")
    names = list(df.columns[2:-1])
    games = rng.permutation(df.game.unique())
    a, b = int(.7 * len(games)), int(.85 * len(games))
    part = {k: df[df.game.isin(s)] for k, s in zip(("train", "val", "test"), (games[:a], games[a:b], games[b:]))}
    X = {k: v[names].to_numpy() for k, v in part.items()}
    y = {k: v.leak.to_numpy() for k, v in part.items()}
    mean, std = X["train"].mean(0), X["train"].std(0) + 1e-6
    Z = {k: (v - mean) / std for k, v in X.items()}
    print({k: len(v) for k, v in y.items()})

    net = MLP(SIZES, rng)
    params = net.W + net.b
    m = [np.zeros_like(p) for p in params]; v = [np.zeros_like(p) for p in params]
    best, best_params, wait, t, curve = 9, None, 0, 0, []
    lr, batch = 2e-3, 256
    for epoch in range(150):
        order = rng.permutation(len(y["train"]))
        for s in range(0, len(order), batch):
            idx = order[s:s + batch]
            t += 1
            for i, g in enumerate(net.grads(Z["train"][idx], y["train"][idx])):
                m[i] = .9 * m[i] + .1 * g
                v[i] = .999 * v[i] + .001 * g * g
                params[i] -= lr * (m[i] / (1 - .9 ** t)) / (np.sqrt(v[i] / (1 - .999 ** t)) + 1e-8)
        tr, va = net.loss(Z["train"], y["train"]), net.loss(Z["val"], y["val"])
        curve.append((epoch, tr, va))
        if va < best - 1e-5:
            best, best_params, wait = va, [p.copy() for p in params], 0
        else:
            wait += 1
            if wait == 8: lr *= .4
            if wait == 18: break
    for p, q in zip(params, best_params): p[...] = q
    print("эпох:", len(curve))

    lin = LinearRegression().fit(Z["train"], y["train"])
    gb = HistGradientBoostingRegressor(random_state=0).fit(Z["train"], y["train"])
    res = {"Среднее": metrics(y["test"], np.full(len(y["test"]), y["train"].mean())),
           "Линейная регрессия": metrics(y["test"], lin.predict(Z["test"])),
           "Градиентный бустинг": metrics(y["test"], gb.predict(Z["test"])),
           "Нейросеть": metrics(y["test"], net.predict(Z["test"]))}
    for k, r in res.items(): print(f"{k:22}", {a: round(b, 4) for a, b in r.items()})

    # Важность признака: насколько растёт ошибка, если его значения перемешать.
    base = res["Нейросеть"]["MAE"]
    imp = {}
    for i, n in enumerate(names):
        Q = Z["test"].copy(); Q[:, i] = rng.permutation(Q[:, i])
        imp[n] = metrics(y["test"], net.predict(Q))["MAE"] - base

    row = lambda a: " ".join(f"{x:.7g}" for x in np.ravel(a))
    lines = [" ".join(map(str, SIZES)), row(mean), row(std)]
    for W, b_ in zip(net.W, net.b): lines += [row(W), row(b_)]
    OUT.write_text("\n".join(lines) + "\n")
    pd.DataFrame(curve, columns=["epoch", "train", "val"]).to_csv(HERE / "data/learning_curve.csv", index=False)
    pd.DataFrame({"y": y["test"], "p": net.predict(Z["test"])}).to_csv(HERE / "data/test_predictions.csv", index=False)
    (HERE / "data/metrics.json").write_text(json.dumps(
        {"models": res, "importance": imp, "sizes": {k: len(v) for k, v in y.items()}, "grad_check": float(err)}, ensure_ascii=False, indent=1))


if __name__ == "__main__":
    main()
