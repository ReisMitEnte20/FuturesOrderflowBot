import { create } from "zustand";
import type { ChatTurn } from "@/lib/llmApi";

// Chatverlauf mit der lokalen KI – nur im Speicher (nicht dauerhaft gespeichert), chronologisch.
interface LlmChatState {
  turns: ChatTurn[];
  add: (t: Omit<ChatTurn, "id" | "timestamp">) => string;
  update: (id: string, f: (t: ChatTurn) => Partial<ChatTurn>) => void;
  clear: () => void;
}

export const useLlmChatStore = create<LlmChatState>((set) => ({
  turns: [],
  add: (t) => {
    const id = `llm-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
    set((s) => ({ turns: [...s.turns, { ...t, id, timestamp: new Date().toISOString() }].slice(-200) }));
    return id;
  },
  update: (id, f) => set((s) => ({ turns: s.turns.map((t) => (t.id === id ? { ...t, ...f(t) } : t)) })),
  clear: () => set({ turns: [] }),
}));
