import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../providers/session";

// Whether the signed-in user has a key, so that their questions and answers are encrypted, and when it may change again.
export function useEncryption() {
  const { api } = useSession();
  return useQuery({
    queryKey: ["encryption"],
    queryFn: ({ signal }) => api.encryption(signal),
    staleTime: 60_000,
    refetchInterval: 300_000,
  });
}
