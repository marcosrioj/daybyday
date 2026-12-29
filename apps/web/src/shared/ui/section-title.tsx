import type { ReactNode } from "react";
import type { LucideIcon } from "lucide-react";

// Starts one section of a details page: an icon in the colour of the section, its name, how much it holds and its tools,
// all over one line. The colour never stands alone, because the icon and the name say the same.
export function SectionTitle({
  icon: Icon,
  title,
  tone = "blue",
  count,
  id,
  level: Heading = "h3",
  children,
}: {
  icon: LucideIcon;
  title: string;
  tone?: "blue" | "green" | "cyan" | "amber" | "violet" | "pink";
  count?: ReactNode;
  id?: string;
  level?: "h2" | "h3";
  children?: ReactNode;
}) {
  return (
    <div className="section-title" data-tone={tone}>
      <span className="icon-block" aria-hidden>
        <Icon />
      </span>
      <Heading id={id}>
        {title}
        {!!count && <small> · {count}</small>}
      </Heading>
      {children}
    </div>
  );
}
