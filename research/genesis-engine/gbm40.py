"""Kleines Gradient-Boosting (quadratischer Fehler) nur mit numpy - fuer GENESIS Studie 40.
Histogramm-Splits je Merkmal (Quantilgrenzen aus den Trainingsdaten), Baumtiefe fest, Mindestblattgroesse, L2-Schrumpfung.
Deterministisch (keine Zufallsauswahl). Keine Orders, nur Forschung."""
from __future__ import annotations

import numpy as np


class GBM:
    def __init__(self, n_trees: int = 200, lr: float = 0.05, depth: int = 3, min_leaf: int = 400, n_bins: int = 32, l2: float = 1.0):
        self.n_trees, self.lr, self.depth, self.min_leaf, self.n_bins, self.l2 = n_trees, lr, depth, min_leaf, n_bins, l2
        self.edges: list[np.ndarray] = []
        self.nb: list[int] = []
        self.base = 0.0
        self.trees: list[tuple[np.ndarray, ...]] = []

    # ------------------------------------------------------------------ Binning
    def _bin(self, X: np.ndarray) -> np.ndarray:
        B = np.empty(X.shape, np.int32)
        for j in range(X.shape[1]):
            B[:, j] = np.searchsorted(self.edges[j], X[:, j], side="right")
        return B

    # ------------------------------------------------------------------ Training
    def fit(self, X: np.ndarray, y: np.ndarray) -> "GBM":
        X = np.nan_to_num(np.asarray(X, np.float64)); y = np.asarray(y, np.float64)
        qs = np.linspace(0, 1, self.n_bins + 1)[1:-1]
        self.edges = [np.unique(np.quantile(X[:, j], qs)) for j in range(X.shape[1])]
        self.nb = [len(e) + 1 for e in self.edges]
        B = self._bin(X)
        self.base = float(y.mean())
        F = np.full(len(y), self.base)
        self.trees = []
        for _ in range(self.n_trees):
            tree = self._grow(B, y - F)
            F += self.lr * self._apply(tree, B)
            self.trees.append(tree)
        return self

    def _grow(self, B: np.ndarray, r: np.ndarray) -> tuple[np.ndarray, ...]:
        feat, thr, left, right, value = [], [], [], [], []

        def make(idx: np.ndarray, depth: int) -> int:
            rs = r[idx]; tot_s = float(rs.sum()); tot_n = len(idx)
            me = len(value)
            feat.append(-1); thr.append(-1); left.append(-1); right.append(-1); value.append(tot_s / (tot_n + self.l2))
            if depth >= self.depth or tot_n < 2 * self.min_leaf:
                return me
            parent = tot_s ** 2 / (tot_n + self.l2)
            best = (0.0, -1, -1)
            for j in range(B.shape[1]):
                b = B[idx, j]
                cnt = np.bincount(b, minlength=self.nb[j]); sm = np.bincount(b, weights=rs, minlength=self.nb[j])
                cl = np.cumsum(cnt)[:-1]; sl = np.cumsum(sm)[:-1]
                cr = tot_n - cl; sr = tot_s - sl
                ok = (cl >= self.min_leaf) & (cr >= self.min_leaf)
                if not ok.any():
                    continue
                gain = np.where(ok, sl ** 2 / (cl + self.l2) + sr ** 2 / (cr + self.l2) - parent, -np.inf)
                t = int(np.argmax(gain))
                if gain[t] > best[0] + 1e-12:
                    best = (float(gain[t]), j, t)
            if best[1] < 0:
                return me
            _, j, t = best
            m = B[idx, j] <= t
            feat[me], thr[me] = j, t
            lft = make(idx[m], depth + 1)
            rgt = make(idx[~m], depth + 1)
            left[me], right[me] = lft, rgt
            return me

        make(np.arange(len(r)), 0)
        return (np.array(feat), np.array(thr), np.array(left), np.array(right), np.array(value))

    def _apply(self, tree: tuple[np.ndarray, ...], B: np.ndarray) -> np.ndarray:
        feat, thr, left, right, value = tree
        pos = np.zeros(len(B), np.int64)
        for _ in range(self.depth + 1):
            f = feat[pos]
            inner = np.flatnonzero(f >= 0)
            if len(inner) == 0:
                break
            p = pos[inner]
            go_left = B[inner, f[inner]] <= thr[p]
            pos[inner] = np.where(go_left, left[p], right[p])
        return value[pos]

    # ------------------------------------------------------------------ Vorhersage
    def predict(self, X: np.ndarray) -> np.ndarray:
        B = self._bin(np.nan_to_num(np.asarray(X, np.float64)))
        out = np.full(len(B), self.base)
        for tree in self.trees:
            out += self.lr * self._apply(tree, B)
        return out

    def importance(self) -> np.ndarray:
        """Anzahl der Splits je Merkmal (grobe Wichtigkeit, nur beschreibend)."""
        imp = np.zeros(len(self.edges))
        for feat, *_ in self.trees:
            for f in feat[feat >= 0]:
                imp[f] += 1
        return imp
