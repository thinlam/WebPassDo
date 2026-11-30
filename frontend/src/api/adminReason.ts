// Reason an admin must give when acting on someone else's order (sent as X-Admin-Reason).
let reason = ''

export function setAdminReason(value: string) {
  reason = value.trim()
}

export function getAdminReasonHeader() {
  return reason ? encodeURIComponent(reason) : ''
}
