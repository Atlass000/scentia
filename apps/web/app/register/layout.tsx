import { HumanCheckProvider } from '@/components/HumanCheckContext';

// Reads the public Turnstile site key at run time (not at build time), so one image works in every environment.
export const dynamic = 'force-dynamic';

export default function RegisterLayout({ children }: { children: React.ReactNode }) {
  const siteKey = process.env.TURNSTILE_SITE_KEY?.trim() || null;
  return <HumanCheckProvider siteKey={siteKey}>{children}</HumanCheckProvider>;
}
