import { escapeLike } from '@allors/system/workspace/domain';

describe('escapeLike', () => {
  it('puts a backslash before what a pattern reads', () => {
    expect(escapeLike('100%')).toBe('100\\%');
    expect(escapeLike('a_b')).toBe('a\\_b');
    expect(escapeLike('a\\b')).toBe('a\\\\b');
    expect(escapeLike('\\%_\\')).toBe('\\\\\\%\\_\\\\');
  });

  it('leaves other text as it is', () => {
    expect(escapeLike('')).toBe('');
    expect(escapeLike('[abc] a.b*c?\n')).toBe('[abc] a.b*c?\n');
  });
});
