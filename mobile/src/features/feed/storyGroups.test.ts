import type { EditorStory } from '@/api/contracts/feed';

import { groupSpan, playingOrder, storyGroups } from './storyGroups';

const story = (id: string, group: string): EditorStory => ({
  id,
  author: { name: group, imageUrl: null, brandId: group, group },
  imageUrl: null,
  headline: id,
  product: null,
  publishedAt: '2026-12-23T10:00:00Z',
});

describe('story circles per brand (request 2026-12-23 §2.4)', () => {
  const list = [story('a1', 'a'), story('b1', 'b'), story('a2', 'a'), story('c1', 'c'), story('b2', 'b')];

  it('groups by author group in first-seen order, each group in its incoming order', () => {
    expect(storyGroups(list).map((g) => [g.key, g.stories.map((s) => s.id)])).toEqual([
      ['a', ['a1', 'a2']],
      ['b', ['b1', 'b2']],
      ['c', ['c1']],
    ]);
    expect(playingOrder(list).map((s) => s.id)).toEqual(['a1', 'a2', 'b1', 'b2', 'c1']);
  });

  it('the progress bars count the current circle', () => {
    const ordered = playingOrder(list);
    expect(groupSpan(ordered, 0)).toEqual({ start: 0, count: 2 });
    expect(groupSpan(ordered, 3)).toEqual({ start: 2, count: 2 });
    expect(groupSpan(ordered, 4)).toEqual({ start: 4, count: 1 });
  });
});
