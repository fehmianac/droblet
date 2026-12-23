import type { EditorStory } from '@/api/contracts/feed';

export type StoryGroup = { key: string; stories: EditorStory[] };

/**
 * The story row's circles (request 2026-12-23 §2.4): one per brand (author group), in the order the server sends the
 * groups (followed brands first), each group's stories in playing order. Stories of a group that arrive apart are
 * brought together under the group's first place.
 */
export function storyGroups(stories: readonly EditorStory[]): StoryGroup[] {
  const groups = new Map<string, EditorStory[]>();
  for (const story of stories) {
    const list = groups.get(story.author.group);
    if (list) list.push(story);
    else groups.set(story.author.group, [story]);
  }
  return [...groups].map(([key, list]) => ({ key, stories: list }));
}

/** The viewer's playing order: group after group. */
export function playingOrder(stories: readonly EditorStory[]): EditorStory[] {
  return storyGroups(stories).flatMap((g) => g.stories);
}

/** Where `index` sits in its group, for the progress bars: the group's first index and size. */
export function groupSpan(ordered: readonly EditorStory[], index: number): { start: number; count: number } {
  const key = ordered[index]?.author.group;
  if (key === undefined) return { start: 0, count: ordered.length };
  let start = index;
  while (start > 0 && ordered[start - 1]!.author.group === key) start--;
  let end = index;
  while (end + 1 < ordered.length && ordered[end + 1]!.author.group === key) end++;
  return { start, count: end - start + 1 };
}
