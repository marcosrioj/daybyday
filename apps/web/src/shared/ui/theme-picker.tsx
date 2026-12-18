import { Monitor, Moon, Sun } from "lucide-react";
import { usePreferences } from "../../providers/preferences";

const options = [
  { id: "system", label: "System", icon: Monitor },
  { id: "light", label: "Light", icon: Sun },
  { id: "dark", label: "Dark", icon: Moon },
] as const;

export function ThemePicker() {
  const { theme, setTheme } = usePreferences();
  return (
    <fieldset className="theme-picker">
      <legend>Theme</legend>
      <div>
        {options.map(({ id, label, icon: Icon }) => (
          <label key={id}>
            <input
              type="radio"
              name="theme"
              value={id}
              checked={theme === id}
              onChange={() => setTheme(id)}
            />
            <span>
              <Icon aria-hidden />
              {label}
            </span>
          </label>
        ))}
      </div>
    </fieldset>
  );
}
