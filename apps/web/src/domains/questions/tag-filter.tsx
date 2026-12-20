import { createContext, useContext, useState, type PropsWithChildren } from "react";

const ActiveTag = createContext<{ tag: string; select: (tag: string) => void } | null>(null);

// A related tag can be renamed or removed while the filtered list is hidden.
export function TagFilter({ initial, children }: PropsWithChildren<{ initial: string }>) {
  const [tag, select] = useState(initial);
  return <ActiveTag value={{ tag, select }}>{children}</ActiveTag>;
}

export function useTagFilter() {
  return useContext(ActiveTag)!;
}
