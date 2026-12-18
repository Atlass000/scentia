'use client';

import { useEffect } from 'react';

// Plays the short entrance (about 900 ms) once per browser session, then never again. The page is fully readable from the first
// paint: the entrance only lifts a veil over the decorative layer, it never hides text or blocks input.
export function Intro({ targetId }: { targetId: string }) {
  useEffect(() => {
    try {
      if (sessionStorage.getItem('scentia-intro') === '1') return;
      sessionStorage.setItem('scentia-intro', '1');
    } catch {
      return; // storage blocked: skip the entrance
    }
    const el = document.getElementById(targetId);
    if (!el) return;
    el.classList.add('intro-play');
    const done = window.setTimeout(() => el.classList.remove('intro-play'), 1200);
    return () => window.clearTimeout(done);
  }, [targetId]);
  return null;
}
