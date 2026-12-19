'use client';

import { createContext, useContext, type ReactNode } from 'react';

// Whether sign-up needs an invitation code (closed pilot). Read on the server at run time from the API.
const InviteContext = createContext(false);

export function PilotProvider({ inviteRequired, children }: { inviteRequired: boolean; children: ReactNode }) {
  return <InviteContext.Provider value={inviteRequired}>{children}</InviteContext.Provider>;
}

export function useInviteRequired(): boolean {
  return useContext(InviteContext);
}
