import { WeeklyRule, minutesOf, toApiTime, toInputTime, weeklyProblems } from './admin-api';

const rule = (dayOfWeek: WeeklyRule['dayOfWeek'], startTime: string, endTime: string): WeeklyRule => ({ dayOfWeek, startTime, endTime });

describe('admin time helpers', () => {
  it('converts between input and API times', () => {
    expect(toApiTime('09:30')).toBe('09:30:00');
    expect(toApiTime('09:30:00')).toBe('09:30:00');
    expect(toInputTime('17:00:00')).toBe('17:00');
    expect(toInputTime(null)).toBe('');
  });

  it('treats an end of midnight as 24:00', () => {
    expect(minutesOf('00:00:00', true)).toBe(1440);
    expect(minutesOf('00:00:00')).toBe(0);
  });
});

describe('weeklyProblems', () => {
  it('accepts separate ranges and ranges ending at midnight', () => {
    expect(weeklyProblems([rule('Sunday', '10:00:00', '14:00:00'), rule('Sunday', '17:00:00', '00:00:00')])).toBeNull();
  });

  it('accepts touching ranges', () => {
    expect(weeklyProblems([rule('Monday', '10:00:00', '12:00:00'), rule('Monday', '12:00:00', '14:00:00')])).toBeNull();
  });

  it('rejects a range that ends before it starts', () => {
    expect(weeklyProblems([rule('Monday', '14:00:00', '10:00:00')])).toBe('order');
  });

  it('rejects overlaps on the same day only', () => {
    expect(weeklyProblems([rule('Tuesday', '10:00:00', '14:00:00'), rule('Tuesday', '13:00:00', '15:00:00')])).toBe('overlap');
    expect(weeklyProblems([rule('Tuesday', '10:00:00', '14:00:00'), rule('Wednesday', '13:00:00', '15:00:00')])).toBeNull();
  });
});
