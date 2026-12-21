import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import vm from "node:vm";

const file = new URL("../public/pulse24/engine.js", import.meta.url);
const { Tape, Bars } = vm.runInNewContext(readFileSync(file, "utf8") + "\n({ Tape, Bars })");

test("RangeXV: equality holds, trigger becomes next bar; rewind removes later wick", () => {
  const tape = new Tape();
  for (const p of [100, 101, 102, 99, 98.75])
    tape.add("2026-01-05T13:00:00.0010000Z", p, 2, "S", "MNQH6");
  const stream = new Bars(tape, 4, 1);
  stream.extend();
  assert.equal(stream.b.length, 3);
  assert.equal(stream.b[0].c, 404);
  assert.equal(stream.b[0].h, 408);
  assert.equal(stream.b[0].v, 4);
  assert.equal(stream.at(1)[1].h, 404);
  assert.equal(stream.at(1)[1].end, undefined);
  assert.equal(stream.b[1].c, 396);
  assert.equal(stream.b[1].j, 3);
  assert.equal(stream.b[2].i, 4);
  assert.equal(stream.b.reduce((sum, b) => sum + b.d, 0), -10);
});

test("M5 UTC boundary, unknown side, gap and timestamp ordering", () => {
  const tape = new Tape();
  tape.add("2026-01-05T14:34:59.9999999Z", 100, 4, "U");
  tape.add("2026-01-05T14:35:00Z", 101, 6, "B");
  tape.add("2026-01-05T14:36:01Z", 102, 2, "S");
  const stream = new Bars(tape, 5);
  stream.extend();
  assert.equal(stream.b[0].unknown, 4);
  assert.equal(stream.b[0].d, 0);
  assert.equal(stream.b[1].gap, true);
  assert.equal(stream.at(1)[1].gap, undefined);
  assert.equal(stream.b[2].d, -2);
  assert.throws(() => tape.add("2026-01-05T14:35:00Z", 100, 1, "B"));
});
