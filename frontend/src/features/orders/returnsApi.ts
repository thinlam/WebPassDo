import { apiClient } from '../../api/client'
import type { ApiResponse, OrderDetail } from '../../types'
import { unwrap } from '../../utils/api'

export type RefundAccountInput = { bankName: string; accountNumber: string; accountHolderName: string }

export type ReturnCaseInput = {
  reasonCode: string
  reasonNote: string
  evidenceIds: string[]
  refundAccount: RefundAccountInput
}

export type AdminDispute = {
  id: string
  orderId: string
  orderCode: string
  orderStatus: string
  openedByType: string
  reasonCode: string
  reasonNote: string
  createdAt: string
  resolveDueAt: string
  overdue: boolean
}

export type AdminEscalation = { orderId: string; orderCode: string; type: string; since: string }

const action = (id: string, path: string, body?: unknown) =>
  unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/${path}`, body))

export const returnsApi = {
  requestReturn: (id: string, input: ReturnCaseInput) => action(id, 'request-return', input),
  openDispute: (id: string, input: ReturnCaseInput) => action(id, 'dispute', input),
  withdraw: (id: string) => action(id, 'withdraw-return'),
  accept: (id: string) => action(id, 'accept-return'),
  reject: (id: string, reason: string) => action(id, 'reject-return', { reason }),
  ship: (id: string, carrier: string, trackingCode: string) => action(id, 'return-shipment', { carrier, trackingCode }),
  received: (id: string) => action(id, 'confirm-return-received'),
  reportIssue: (id: string, reason: string, evidenceIds: string[]) =>
    action(id, 'report-return-issue', { reason, evidenceIds }),
  addEvidence: (id: string, attachmentId: string | null, text: string) =>
    action(id, 'evidence', { attachmentId, text: text || null }),

  adminDisputes: () => unwrap(apiClient.get<ApiResponse<AdminDispute[]>>('/admin/disputes')),
  adminEscalations: () => unwrap(apiClient.get<ApiResponse<AdminEscalation[]>>('/admin/escalations')),
  resolve: (disputeId: string, resolution: string, resolutionNote: string) =>
    unwrap(
      apiClient.post<ApiResponse<OrderDetail>>(`/admin/disputes/${disputeId}/resolve`, { resolution, resolutionNote }),
    ),
}
