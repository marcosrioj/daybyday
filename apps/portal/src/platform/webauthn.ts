export type AssertionRequest = {
  required: boolean;
  options: PublicKeyCredentialRequestOptionsJSON | null;
};
type CredentialPayload = {
  id: string;
  rawId: string;
  type: "public-key";
  response: Record<string, unknown>;
};

export class AuthenticatorError extends Error {}
export function supported() {
  return (
    window.isSecureContext &&
    location.hostname === "localhost" &&
    typeof PublicKeyCredential !== "undefined" &&
    typeof PublicKeyCredential.parseRequestOptionsFromJSON === "function" &&
    typeof PublicKeyCredential.parseCreationOptionsFromJSON === "function" &&
    typeof PublicKeyCredential.prototype.toJSON === "function"
  );
}

async function credential(
  create: () => Promise<Credential | null>,
): Promise<CredentialPayload> {
  if (!supported()) throw new AuthenticatorError();
  try {
    const result = await create();
    if (!(result instanceof PublicKeyCredential))
      throw new AuthenticatorError();
    return result.toJSON();
  } catch {
    throw new AuthenticatorError();
  }
}
export function registerKey(
  options: PublicKeyCredentialCreationOptionsJSON,
  signal: AbortSignal,
) {
  if (
    options.rp.id !== "localhost" ||
    options.authenticatorSelection?.userVerification !== "required"
  )
    throw new AuthenticatorError();
  return credential(() =>
    navigator.credentials.create({
      publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options),
      signal,
    }),
  );
}
export function assertKey(
  options: PublicKeyCredentialRequestOptionsJSON | null,
  signal: AbortSignal,
) {
  if (
    !options ||
    options.rpId !== "localhost" ||
    options.userVerification !== "required"
  )
    throw new AuthenticatorError();
  return credential(() =>
    navigator.credentials.get({
      publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options),
      signal,
    }),
  );
}
