import type { ComponentPropsWithoutRef } from "react";
import type { Page } from "../constants/app";
import { canLeaveDraft, routeHash, visit } from "../lib/route";

type Props = Omit<ComponentPropsWithoutRef<"a">, "href" | "onClick"> & {
  page: Page;
  path: string[];
  replace?: boolean;
  back?: boolean;
  onNavigate?: () => void;
};

// Preserve normal link behaviour for copy, new tabs and modified clicks.
export function RouteLink({ page, path, replace, back, onNavigate, ...props }: Props) {
  const href = routeHash(page, path);
  return (
    <a
      {...props}
      href={href}
      onClick={(event) => {
        if (event.button !== 0 || event.ctrlKey || event.metaKey || event.altKey || event.shiftKey)
          return;
        event.preventDefault();
        if (!canLeaveDraft()) return;
        onNavigate?.();
        if (back && history.state?.parent === href) history.back();
        else visit(page, path, replace);
      }}
    />
  );
}
