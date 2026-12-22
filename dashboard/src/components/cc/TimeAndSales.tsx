// Kommandozentrale – Time & Sales: die letzten echten Trades aus dem gemeinsamen Stream (neueste oben).
import { useEffect, useState } from "react";
import type { Tick } from "@/lib/ccApi";
import { marketStream } from "@/lib/cc/marketStream";
import { fmtInt, fmtPrice } from "@/lib/cc/format";
import { cn } from "@/lib/utils";
import { DataNotice } from "./ui";

const tf = new Intl.DateTimeFormat("de-DE", { hour: "2-digit", minute: "2-digit", second: "2-digit", fractionalSecondDigits: 3 } as Intl.DateTimeFormatOptions);

export function TimeAndSales({ className, rows = 60 }: { className?: string; rows?: number }) {
  const [ticks, setTicks] = useState<Tick[]>([]);
  useEffect(() => {
    let v = -1;
    const t = setInterval(() => {
      if (marketStream.version === v) return;
      v = marketStream.version;
      setTicks(marketStream.tape.slice(-rows).reverse());
    }, 250);
    return () => clearInterval(t);
  }, [rows]);
  return (
    <section className={cn("cc-panel flex min-h-0 flex-col", className)} data-testid="time-sales">
      <header className="cc-head"><h2 className="cc-title">Time &amp; Sales</h2><span className="ml-auto truncate text-[10.5px] text-[var(--cc-muted)]" title="B = Käufer-Aggressor · S = Verkäufer-Aggressor · U = Seite unbekannt">B / S / U = Aggressor</span></header>
      <div className="min-h-0 flex-1 overflow-y-auto">
        {ticks.length === 0 ? <DataNotice kind="empty">Noch keine Trades empfangen.</DataNotice> : (
          <table className="cc-table">
            <tbody>
              {ticks.map((t, i) => (
                <tr key={`${t[0]}-${i}`} className={cn(t[2] >= 20 && "bg-[rgba(47,211,198,0.06)]")}>
                  <td className="cc-num !py-[2px] text-[11px] text-[var(--cc-muted)]">{tf.format(t[0])}</td>
                  <td className={cn("cc-num num !py-[2px] text-[11.5px]", t[3] === "B" ? "cc-up" : t[3] === "S" ? "cc-down" : "text-[var(--fg-dim)]")}>{fmtPrice(t[1])}</td>
                  <td className={cn("cc-num num !py-[2px] text-[11.5px]", t[2] >= 20 ? "font-bold text-[var(--fg)]" : "text-[var(--fg-dim)]")}>{fmtInt(t[2])}</td>
                  <td className="cc-num !py-[2px] text-center text-[10.5px] text-[var(--cc-muted)]">{t[3]}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
    </section>
  );
}
