import { useSyncExternalStore } from 'react'
import { authStore, type AuthSnapshot } from './authService'

/** React view of the session store; re-renders on sign-in, refresh and sign-out. */
export function useAuth(): AuthSnapshot {
  return useSyncExternalStore(authStore.subscribe, authStore.getSnapshot)
}
