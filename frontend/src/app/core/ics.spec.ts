import { buildIcs } from './ics';

describe('buildIcs', () => {
  it('writes UTC start and end times and escapes text', () => {
    const ics = buildIcs({
      uid: 'abc',
      startUtc: '2027-01-03T08:00:00Z',
      endUtc: '2027-01-03T09:00:00Z',
      title: 'Session, Salam',
      description: 'Call 01006401392',
    });
    expect(ics).toContain('DTSTART:20270103T080000Z');
    expect(ics).toContain('DTEND:20270103T090000Z');
    expect(ics).toContain('SUMMARY:Session\\, Salam');
    expect(ics.split('\r\n')[0]).toBe('BEGIN:VCALENDAR');
  });
});
