import * as Menu from '@radix-ui/react-dropdown-menu';
import { useCallback, useSyncExternalStore } from 'react';
import type { Awareness } from 'y-protocols/awareness';

type Person = { id: number; name: string; color: string };

function Avatar({ person }: { person: Person }) {
  const initials = person.name
    .split(/\s+/)
    .slice(0, 2)
    .map((word) => Array.from(word)[0])
    .join('');
  return (
    <span
      aria-hidden="true"
      title={person.name}
      className="grid size-8 shrink-0 place-items-center rounded-full border-2 border-white text-[11px] font-semibold text-white"
      style={{ backgroundColor: person.color }}
    >
      {initials.toUpperCase()}
    </span>
  );
}

export function Collaborators({ awareness }: { awareness: Awareness }) {
  const subscribe = useCallback(
    (notify: () => void) => {
      awareness.on('change', notify);
      return () => awareness.off('change', notify);
    },
    [awareness],
  );
  // Snapshot only names and colors so cursor motion doesn't render the header again.
  const snapshot = useSyncExternalStore(subscribe, () => {
    const people: Person[] = [];
    awareness.getStates().forEach(({ user }, id) => {
      if (user) people.push({ id, name: user.name, color: user.color });
    });
    return JSON.stringify(people);
  });
  const people: Person[] = JSON.parse(snapshot);
  if (!people.length) return null;
  const title = people.length === 1 ? '1 person here' : people.length + ' people here';
  return (
    <Menu.Root>
      <Menu.Trigger
        aria-label={title}
        title={title}
        className="flex -space-x-2 rounded-full focus-visible:outline-primary"
      >
        {people.slice(0, 3).map((person) => (
          <Avatar key={person.id} person={person} />
        ))}
        {people.length > 3 && (
          <span className="grid size-8 place-items-center rounded-full border-2 border-white bg-indigo-100 text-xs font-semibold text-primary">
            +{people.length - 3}
          </span>
        )}
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Content
          align="end"
          sideOffset={8}
          className="z-30 max-h-72 w-60 overflow-y-auto rounded-lg border border-border bg-surface p-2 text-ink shadow-lg"
        >
          <Menu.Label className="px-2 py-1.5 text-xs font-semibold text-muted">{title}</Menu.Label>
          {people.map((person) => (
            <Menu.Item
              key={person.id}
              className="flex items-center gap-2 rounded-md px-2 py-1 text-sm outline-none focus:bg-slate-100"
            >
              <Avatar person={person} />
              <span className="truncate">{person.name}</span>
              {person.id === awareness.clientID && <span className="text-xs text-muted">(you)</span>}
            </Menu.Item>
          ))}
        </Menu.Content>
      </Menu.Portal>
    </Menu.Root>
  );
}
