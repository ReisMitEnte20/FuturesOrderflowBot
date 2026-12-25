// Kommandozentrale – Zahlen- und Zeitformate (de-DE, echtes Minuszeichen, feste Nachkommastellen für Preise).
const priceFmt = new Intl.NumberFormat("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2, useGrouping: false });
const moneyFmt = new Intl.NumberFormat("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const money0Fmt = new Intl.NumberFormat("de-DE", { maximumFractionDigits: 0 });
const intFmt = new Intl.NumberFormat("de-DE", { maximumFractionDigits: 0 });

export const DASH = "–";

export function fmtPrice(x: number | null | undefined): string {
  return x == null || !Number.isFinite(x) ? DASH : priceFmt.format(x).replace("-", "−");
}

/** Geld mit Vorzeichen (+/−) und „$“. digits 0 für kompakte Kacheln. */
export function fmtUsd(x: number | null | undefined, opts: { signed?: boolean; digits?: 0 | 2 } = {}): string {
  if (x == null || !Number.isFinite(x)) return DASH;
  const f = opts.digits === 0 ? money0Fmt : moneyFmt;
  const sign = x < 0 ? "−" : opts.signed && x > 0 ? "+" : "";
  return `${sign}${f.format(Math.abs(x))} $`;
}

export function fmtInt(x: number | null | undefined): string {
  return x == null || !Number.isFinite(x) ? DASH : intFmt.format(x).replace("-", "−");
}

export function fmtNum(x: number | null | undefined, digits = 2): string {
  if (x == null || !Number.isFinite(x)) return x === Infinity ? "∞" : DASH;
  return x.toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: digits }).replace("-", "−");
}

export function fmtPct(x: number | null | undefined, digits = 1): string {
  return x == null || !Number.isFinite(x) ? DASH : `${(x * 100).toLocaleString("de-DE", { minimumFractionDigits: digits, maximumFractionDigits: digits })} %`;
}

export function fmtR(x: number | null | undefined): string {
  if (x == null || !Number.isFinite(x)) return DASH;
  return `${x > 0 ? "+" : x < 0 ? "−" : ""}${Math.abs(x).toLocaleString("de-DE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })} R`;
}

export function fmtTicks(x: number | null | undefined): string {
  if (x == null || !Number.isFinite(x)) return DASH;
  return `${x > 0 ? "+" : x < 0 ? "−" : ""}${Math.abs(x)} T`;
}

const timeFmt = new Intl.DateTimeFormat("de-DE", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
const hmFmt = new Intl.DateTimeFormat("de-DE", { hour: "2-digit", minute: "2-digit" });
const dateFmt = new Intl.DateTimeFormat("de-DE", { day: "2-digit", month: "2-digit" });
const etFmt = new Intl.DateTimeFormat("de-DE", { hour: "2-digit", minute: "2-digit", timeZone: "America/New_York" });

const toMs = (x: string | number | null | undefined): number | null => {
  if (x == null || x === "") return null;
  const ms = typeof x === "number" ? x : Date.parse(x);
  return Number.isFinite(ms) ? ms : null;
};

/** Ortszeit HH:MM:SS */
export function fmtTime(x: string | number | null | undefined): string {
  const ms = toMs(x);
  return ms == null ? DASH : timeFmt.format(ms);
}
export function fmtHm(x: string | number | null | undefined): string {
  const ms = toMs(x);
  return ms == null ? DASH : hmFmt.format(ms);
}
export function fmtDate(x: string | number | null | undefined): string {
  const ms = toMs(x);
  return ms == null ? DASH : dateFmt.format(ms);
}
/** New-York-Zeit HH:MM (für Sessiongrenzen) */
export function fmtEt(x: string | number | null | undefined): string {
  const ms = toMs(x);
  return ms == null ? DASH : `${etFmt.format(ms)} ET`;
}
export function fmtDay(day: string | null | undefined): string {
  if (!day) return DASH;
  const [y, m, d] = day.split("-");
  return `${d}.${m}.${y.slice(2)}`;
}

/** Versionsangabe: reine Nummern bekommen ein „v“, sprechende Angaben („Adapter 1.3.5 …“) bleiben unverändert. */
export function fmtVersion(v: string | null | undefined): string {
  if (!v) return "–";
  return /^\d/.test(v.trim()) ? `v${v.trim()}` : v.trim();
}
