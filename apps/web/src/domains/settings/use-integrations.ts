import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";

// The providers this host offers and what the signed-in user connected.
export function useIntegrations() {
  const { api } = useSession();
  return useQuery({
    queryKey: ["integrations"],
    queryFn: ({ signal }) => api.integrations(signal),
    staleTime: 15_000,
  });
}

// One line for the shell: the connected providers by name.
export function useConnections() {
  const names = (useIntegrations().data ?? [])
    .filter((item) => item.connected)
    .map((item) => item.name);
  return {
    connected: names.length > 0,
    label: names.length ? names.join(", ") + " connected" : "Integrations",
  };
}
