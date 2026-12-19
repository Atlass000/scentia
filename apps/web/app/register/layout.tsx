import { HumanCheckProvider } from '@/components/HumanCheckContext';
import { PilotProvider } from '@/components/PilotContext';

// Reads the public Turnstile site key and the pilot setting at run time (not at build time), so one image works in every environment.
export const dynamic = 'force-dynamic';

async function inviteRequired(): Promise<boolean> {
  try {
    const response = await fetch(`${process.env.API_URL ?? 'http://localhost:8080'}/api/v1/auth/pilot`, { cache: 'no-store', signal: AbortSignal.timeout(4000) });
    if (!response.ok) return false;
    return ((await response.json()) as { inviteRequired?: boolean }).inviteRequired === true;
  } catch {
    // The API refuses a sign-up without a code anyway; the field just stays hidden if this call fails.
    return false;
  }
}

export default async function RegisterLayout({ children }: { children: React.ReactNode }) {
  const siteKey = process.env.TURNSTILE_SITE_KEY?.trim() || null;
  return (
    <HumanCheckProvider siteKey={siteKey}>
      <PilotProvider inviteRequired={await inviteRequired()}>{children}</PilotProvider>
    </HumanCheckProvider>
  );
}
