import { Slot } from './api';

const time = (iso: string) => Date.parse(iso);
const follows = (first: Slot, second: Slot) => time(first.endUtc) === time(second.startUtc);

/**
 * Updates the picked slots after a tap. Up to `max` back-to-back slots can be picked:
 * tapping a neighbour of the current pick extends it, tapping a picked slot at either
 * end removes it, and tapping anything else starts a new pick.
 */
export function toggleSlot(selected: Slot[], slot: Slot, max: number): Slot[] {
  const index = selected.findIndex(s => s.startUtc === slot.startUtc);
  if (index === 0) return selected.slice(1);
  if (index === selected.length - 1 && index > 0) return selected.slice(0, -1);
  if (index > 0) return [slot]; // middle of a longer pick: start over from here

  if (selected.length > 0 && selected.length < max) {
    if (follows(selected[selected.length - 1], slot)) return [...selected, slot];
    if (follows(slot, selected[0])) return [slot, ...selected];
  }
  return [slot];
}

/** Slots from which `count` back-to-back slots are all open. */
export function validStarts(slots: Slot[], count: number): Slot[] {
  if (count <= 1) return slots;
  const byStart = new Map(slots.map(s => [time(s.startUtc), s]));
  return slots.filter(start => {
    let current = start;
    for (let i = 1; i < count; i++) {
      const next = byStart.get(time(current.endUtc));
      if (!next) return false;
      current = next;
    }
    return true;
  });
}
