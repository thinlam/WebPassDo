import { apiClient } from '../../api/client'
import type {
  ApiResponse,
  DeliverySpeed,
  HandOverPayload,
  OrderDetail,
  OrderListItem,
  OrderPreview,
  OrderRejectReason,
  OrderStatus,
  PagedResult,
  PaymentMethod,
} from '../../types'
import { unwrap } from '../../utils/api'

export const ordersApi = {
  preview: (payload: {
    productId: string
    quantity: number
    shippingAddressId?: string | null
    deliverySpeed: DeliverySpeed
    paymentMethod: PaymentMethod
  }) => unwrap(apiClient.post<ApiResponse<OrderPreview>>('/orders/preview', payload)),

  create: (payload: {
    productId: string
    quantity: number
    shippingAddressId: string
    deliverySpeed: DeliverySpeed
    paymentMethod: PaymentMethod
    note?: string
  }, idempotencyKey: string) =>
    unwrap(
      apiClient.post<ApiResponse<OrderDetail>>('/orders', payload, {
        headers: { 'Idempotency-Key': idempotencyKey },
      }),
    ),

  myPurchases: (params: { page?: number; pageSize?: number; status?: OrderStatus } = {}) =>
    unwrap(
      apiClient.get<ApiResponse<PagedResult<OrderListItem>>>('/orders/my-purchases', { params }),
    ),

  mySales: (params: { page?: number; pageSize?: number; status?: OrderStatus } = {}) =>
    unwrap(apiClient.get<ApiResponse<PagedResult<OrderListItem>>>('/orders/my-sales', { params })),

  getById: (id: string) =>
    unwrap(apiClient.get<ApiResponse<OrderDetail>>(`/orders/${id}`)),

  uploadAttachment: (id: string, kind: 'PaymentProof' | 'RefundProof' | 'Evidence', file: File) => {
    const form = new FormData()
    form.append('file', file)
    return unwrap(
      apiClient.post<ApiResponse<{ id: string; url: string }>>(`/orders/${id}/attachments?kind=${kind}`, form, {
        headers: { 'Content-Type': 'multipart/form-data' },
      }),
    )
  },

  paymentProof: (id: string, attachmentId: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/payment-proof`, { attachmentId })),

  rejectPaymentProof: (id: string, reason: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/reject-payment-proof`, { reason })),

  setRefundAccount: (id: string, account: { bankName: string; accountNumber: string; accountHolderName: string }) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/refund-account`, account)),

  refundProof: (id: string, attachmentId: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/refund-proof`, { attachmentId })),

  confirmPayment: (id: string, note?: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/confirm-payment`, { note })),

  confirm: (id: string, note?: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/confirm`, { note })),

  reject: (id: string, payload: { reasonCode: OrderRejectReason; reasonNote?: string }) =>
    unwrap(
      apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/reject`, {
        reasonCode: payload.reasonCode,
        reasonNote: payload.reasonNote,
      }),
    ),

  cancel: (id: string, reason?: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/cancel`, { reason })),

  sellerCancel: (id: string, payload: { reasonCode: OrderRejectReason; reasonNote?: string }) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/seller-cancel`, payload)),

  confirmRefund: (id: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/confirm-refund`)),

  markPrepared: (id: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/mark-prepared`)),

  handOver: (id: string, payload: HandOverPayload) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/hand-over`, payload)),

  confirmDelivered: (id: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/confirm-delivered`)),

  complete: (id: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/complete`)),

  failDelivery: (id: string, reason: string) =>
    unwrap(apiClient.post<ApiResponse<OrderDetail>>(`/orders/${id}/fail-delivery`, { reason })),
}
