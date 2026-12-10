'use client';

import { useSearchParams } from 'next/navigation';
import { useEffect } from 'react';
import { REF_STORAGE_KEY } from '@/components/ReferralCard';

// Keeps a ?ref=CODE from an invite link in this browser, so it can be used after the first sign-in. Only code-shaped values are kept.
export function RefCapture() {
  const ref = useSearchParams().get('ref');
  useEffect(() => {
    const value = ref?.trim().toUpperCase();
    if (value && /^[A-Z0-9]{8}$/.test(value)) window.localStorage.setItem(REF_STORAGE_KEY, value);
  }, [ref]);
  return null;
}
