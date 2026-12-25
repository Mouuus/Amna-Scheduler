import { Slot } from './api';
import { toggleSlot, validStarts } from './selection';

const slot = (hour: number): Slot => ({
  localStart: `${String(hour).padStart(2, '0')}:00:00`,
  startUtc: `2027-01-03T${String(hour - 2).padStart(2, '0')}:00:00Z`,
  endUtc: `2027-01-03T${String(hour - 1).padStart(2, '0')}:00:00Z`,
});
const [s10, s11, s12, s13] = [slot(10), slot(11), slot(12), slot(13)];
const hours = (slots: Slot[]) => slots.map(s => s.localStart.slice(0, 2));

describe('toggleSlot', () => {
  it('picks a single slot', () => {
    expect(hours(toggleSlot([], s10, 2))).toEqual(['10']);
  });

  it('extends with the next or previous slot', () => {
    expect(hours(toggleSlot([s10], s11, 2))).toEqual(['10', '11']);
    expect(hours(toggleSlot([s11], s10, 2))).toEqual(['10', '11']);
  });

  it('starts over when the slot is not next to the pick', () => {
    expect(hours(toggleSlot([s10], s12, 2))).toEqual(['12']);
  });

  it('never goes beyond the maximum', () => {
    expect(hours(toggleSlot([s10, s11], s12, 2))).toEqual(['12']);
    expect(hours(toggleSlot([s10], s11, 1))).toEqual(['11']);
  });

  it('removes a picked slot when tapped again', () => {
    expect(hours(toggleSlot([s10, s11], s10, 2))).toEqual(['11']);
    expect(hours(toggleSlot([s10, s11], s11, 2))).toEqual(['10']);
    expect(toggleSlot([s10], s10, 2)).toEqual([]);
  });
});

describe('validStarts', () => {
  it('keeps only starts with enough free slots after them', () => {
    expect(hours(validStarts([s10, s11, s13], 2))).toEqual(['10']);
    expect(hours(validStarts([s10, s11, s12, s13], 2))).toEqual(['10', '11', '12']);
    expect(hours(validStarts([s10, s12], 1))).toEqual(['10', '12']);
  });
});
