import { useEffect, useState } from "react";

// Wait for a pause in typing before a list asks the server to filter.
export function useSearchTerm(input: string) {
  const [term, setTerm] = useState(input);
  useEffect(() => {
    const timeout = window.setTimeout(() => setTerm(input.trim()), 250);
    return () => window.clearTimeout(timeout);
  }, [input]);
  return input.trim() ? term : "";
}
