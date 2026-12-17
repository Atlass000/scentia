import type { Metadata } from 'next';

// Personal page: not for search engines.
export const metadata: Metadata = { robots: { index: false, follow: false } };

export default function ForYouLayout({ children }: { children: React.ReactNode }) {
  return children;
}
