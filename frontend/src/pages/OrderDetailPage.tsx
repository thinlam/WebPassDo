import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from 'react-router-dom'
import { useEffect, useState } from 'react'
import { ordersApi } from '../features/orders/api'
import { PaymentPanels } from '../components/orders/PaymentPanels'
import { ReturnPanel } from '../components/orders/ReturnPanel'
import { setAdminReason } from '../api/adminReason'
import { useAuthStore } from '../stores/authStore'
import { Badge, Button, EmptyState, Input, Section, Select, Spinner } from '../components/common/ui'
import { getErrorMessage, resolveMediaUrl } from '../utils/api'
import {
  formatVND,
  formatDate,
  formatDateRange,
  getStatusLabel,
  getStatusTone,
  getDeliverySpeedLabel,
  getPaymentMethodLabel,
  getPaymentStatusLabel,
  ORDER_REJECT_REASON_LABELS,
} from '../lib/orderStatus'
import { DELIVERY_COMPANIES, OTHER_DELIVERY_COMPANY } from '../lib/deliveryCompanies'
import type { HandOverPayload, OrderRejectReason } from '../types'

const emptyHandoverForm: HandOverPayload = {
  deliveryPersonName: '',
  deliveryPersonPhone: '',
  deliveryCompany: '',
  vehicleNumber: '',
  trackingCode: '',
  deliveryNote: '',
  estimatedDeliveryFrom: '',
}

export function OrderDetailPage() {
  const { id = '' } = useParams()
  const queryClient = useQueryClient()
  const user = useAuthStore((s) => s.user)
  const [error, setError] = useState('')
  const [actionNote, setActionNote] = useState('')
  const [rejectReasonCode, setRejectReasonCode] = useState<OrderRejectReason>('OutOfStock')
  const [showHandoverModal, setShowHandoverModal] = useState(false)

  // Never carry one order's admin reason over to another page.
  useEffect(() => () => setAdminReason(''), [id])

  const query = useQuery({
    queryKey: ['order', id],
    queryFn: () => ordersApi.getById(id),
    enabled: !!id,
  })

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['order', id] })
    queryClient.invalidateQueries({ queryKey: ['purchases'] })
    queryClient.invalidateQueries({ queryKey: ['sales'] })
    setError('')
    setActionNote('')
    setRejectReasonCode('OutOfStock')
  }

  const act = (fn: () => Promise<unknown>) => ({
    mutationFn: fn,
    onSuccess: invalidate,
    onError: (err: unknown) => setError(getErrorMessage(err)),
  })

  const confirmPaymentM = useMutation(act(() => ordersApi.confirmPayment(id, actionNote || undefined)))
  const confirmM = useMutation(act(() => ordersApi.confirm(id, actionNote || undefined)))
  const rejectM = useMutation(
    act(() =>
      ordersApi.reject(id, {
        reasonCode: rejectReasonCode,
        reasonNote: actionNote || undefined,
      }),
    ),
  )
  const sellerCancelM = useMutation(
    act(() =>
      ordersApi.sellerCancel(id, { reasonCode: rejectReasonCode, reasonNote: actionNote || undefined }),
    ),
  )
  const confirmRefundM = useMutation(act(() => ordersApi.confirmRefund(id)))
  const cancelM = useMutation(act(() => ordersApi.cancel(id, actionNote || undefined)))
  const markPreparedM = useMutation(act(() => ordersApi.markPrepared(id)))
  const confirmDeliveredM = useMutation(act(() => ordersApi.confirmDelivered(id)))
  const completeM = useMutation(act(() => ordersApi.complete(id)))
  const failDeliveryM = useMutation(act(() => ordersApi.failDelivery(id, actionNote || 'Giao thất bại')))

  const [handoverForm, setHandoverForm] = useState<HandOverPayload>(emptyHandoverForm)
  const [carrierPreset, setCarrierPreset] = useState('')
  const [customCompany, setCustomCompany] = useState('')
  const [handoverFieldErrors, setHandoverFieldErrors] = useState<Record<string, string>>({})
  const [handoverError, setHandoverError] = useState('')

  const resetHandoverForm = () => {
    setHandoverForm(emptyHandoverForm)
    setCarrierPreset('')
    setCustomCompany('')
    setHandoverFieldErrors({})
    setHandoverError('')
  }

  const handOverM = useMutation({
    mutationFn: (payload: HandOverPayload) => ordersApi.handOver(id, payload),
    onSuccess: () => {
      setShowHandoverModal(false)
      resetHandoverForm()
      invalidate()
    },
    onError: (err: unknown) => {
      setHandoverError(getErrorMessage(err))
    },
  })

  const submitHandover = () => {
    if (handOverM.isPending) return

    const errors: Record<string, string> = {}
    const name = handoverForm.deliveryPersonName.trim()
    const phone = handoverForm.deliveryPersonPhone.trim()
    const company =
      carrierPreset === OTHER_DELIVERY_COMPANY
        ? customCompany.trim()
        : carrierPreset.trim()

    if (!name) errors.deliveryPersonName = 'Vui lòng nhập tên người giao'
    if (!phone) errors.deliveryPersonPhone = 'Vui lòng nhập số điện thoại'
    if (!carrierPreset) errors.deliveryCompany = 'Vui lòng chọn đơn vị vận chuyển'
    else if (!company) errors.deliveryCompany = 'Vui lòng nhập đơn vị vận chuyển'

    setHandoverFieldErrors(errors)
    setHandoverError('')
    if (Object.keys(errors).length > 0) return

    const payload: HandOverPayload = {
      deliveryPersonName: name,
      deliveryPersonPhone: phone,
      deliveryCompany: company,
      vehicleNumber: handoverForm.vehicleNumber?.trim() || undefined,
      trackingCode: handoverForm.trackingCode?.trim() || undefined,
      deliveryNote: handoverForm.deliveryNote?.trim() || undefined,
    }

    if (handoverForm.estimatedDeliveryFrom) {
      const eta = new Date(handoverForm.estimatedDeliveryFrom)
      if (!Number.isNaN(eta.getTime())) {
        payload.estimatedDeliveryFrom = eta.toISOString()
        payload.estimatedDeliveryTo = eta.toISOString()
      }
    }

    handOverM.mutate(payload)
  }

  if (query.isLoading) return <Spinner />
  if (!query.data) return <EmptyState title="Không tìm thấy đơn hàng" />

  const o = query.data
  const isBuyer = user?.id === o.buyerId
  const isSeller = user?.id === o.sellerId || user?.role === 'Admin'
  const image = resolveMediaUrl(o.productImageUrl)

  const courierInfo = o.shipment

  return (
    <Section className="max-w-3xl">
      <div className="mb-6 flex items-center justify-between">
        <div>
          <h1 className="font-display text-2xl text-ink">Đơn hàng #{o.orderCode}</h1>
          <p className="text-sm text-muted">Tạo lúc {formatDate(o.createdAt)}</p>
        </div>
        <Badge tone={getStatusTone(o.status)}>{getStatusLabel(o.status)}</Badge>
      </div>

      <div className="space-y-4">
        {/* Product */}
        <Card title="Sản phẩm">
          <div className="flex gap-4">
            <div className="h-16 w-20 overflow-hidden rounded-lg bg-sand">
              {image && <img src={image} alt="" className="h-full w-full object-cover" />}
            </div>
            <div className="flex-1 space-y-1">
              <Link to={`/products/${o.productId}`} className="font-medium hover:text-forest">
                {o.productName}
              </Link>
              <p className="text-sm text-muted">
                {o.quantity}x · {formatVND(o.productTotal)}
              </p>
            </div>
          </div>
          {o.items?.map((item) => (
            <p key={item.productId} className="mt-2 text-xs text-muted">
              Đơn giá: {formatVND(item.unitPrice)} × {item.quantity} = {formatVND(item.lineTotal)}
            </p>
          ))}
        </Card>

        {/* Parties */}
        <div className="grid gap-4 sm:grid-cols-2">
          {o.seller && (
            <Card title="Người bán">
              <p className="font-medium">{o.seller.fullName}</p>
              {o.seller.phoneNumber && <p className="text-sm text-muted">{o.seller.phoneNumber}</p>}
            </Card>
          )}
          {o.buyer && (
            <Card title="Người mua">
              <p className="font-medium">{o.buyer.fullName}</p>
              {o.buyer.phoneNumber && <p className="text-sm text-muted">{o.buyer.phoneNumber}</p>}
            </Card>
          )}
        </div>

        {/* Shipping */}
        <Card title="Vận chuyển">
          <div className="space-y-1 text-sm">
            <p>Tốc độ: {getDeliverySpeedLabel(o.deliverySpeed)}</p>
            <p>Phí ship: {formatVND(o.shippingFee)}</p>
            {(o.estimatedDeliveryFrom || o.estimatedDeliveryTo) && (
              <p>ETA: {formatDateRange(o.estimatedDeliveryFrom, o.estimatedDeliveryTo)}</p>
            )}
            {o.shippingAddress && (
              <p className="text-muted">Giao đến: {o.shippingAddress.fullAddress}</p>
            )}
            {o.pickupAddress && (
              <p className="text-muted">Lấy hàng: {o.pickupAddress.fullAddress}</p>
            )}
            {o.shipment?.trackingCode && <p>Mã vận đơn: {o.shipment.trackingCode}</p>}
          </div>
        </Card>

        {/* Courier info for buyer when Shipping */}
        {isBuyer &&
          o.status === 'Shipping' &&
          courierInfo &&
          (courierInfo.deliveryPersonName ||
            courierInfo.deliveryPersonPhone ||
            courierInfo.shipperName ||
            courierInfo.shipperPhone) && (
          <Card title="Thông tin vận chuyển">
            <div className="space-y-2 text-sm">
              {(courierInfo.deliveryPersonName || courierInfo.shipperName) && (
                <p>Người giao: {courierInfo.deliveryPersonName || courierInfo.shipperName}</p>
              )}
              {(courierInfo.deliveryPersonPhone || courierInfo.shipperPhone) && (
                <div className="flex gap-3">
                  <span>SĐT: {courierInfo.deliveryPersonPhone || courierInfo.shipperPhone}</span>
                  <a
                    href={`tel:${courierInfo.deliveryPersonPhone || courierInfo.shipperPhone}`}
                    className="text-forest hover:underline"
                  >
                    Gọi
                  </a>
                  <a
                    href={`sms:${courierInfo.deliveryPersonPhone || courierInfo.shipperPhone}`}
                    className="text-forest hover:underline"
                  >
                    SMS
                  </a>
                </div>
              )}
              {(courierInfo.deliveryCompany || courierInfo.carrierName) && (
                <p>Đơn vị: {courierInfo.deliveryCompany || courierInfo.carrierName}</p>
              )}
              {courierInfo.vehicleNumber && <p>Biển số: {courierInfo.vehicleNumber}</p>}
              {courierInfo.trackingCode && <p>Mã vận đơn: {courierInfo.trackingCode}</p>}
              {courierInfo.deliveryNote && <p>Ghi chú: {courierInfo.deliveryNote}</p>}
            </div>
          </Card>
        )}

        {/* Payment */}
        <Card title="Thanh toán">
          <div className="space-y-1 text-sm">
            <p>Phương thức: {getPaymentMethodLabel(o.paymentMethod)}</p>
            <p>Trạng thái: {getPaymentStatusLabel(o.paymentStatus)}</p>
            <p className="font-medium text-forest">Tổng: {formatVND(o.grandTotal)}</p>
            {o.payment?.transferContent && (
              <p className="text-muted">Nội dung CK: {o.payment.transferContent}</p>
            )}
          </div>
          <PaymentPanels order={o} isBuyer={isBuyer} isSeller={isSeller} onChanged={invalidate} />
          {o.sellerBankAccount && o.paymentMethod === 'BankTransfer' && (
            <div className="mt-3 rounded-lg border border-line bg-sand/30 p-3 text-sm">
              <p className="mb-1 font-medium">Thông tin chuyển khoản</p>
              <p>Ngân hàng: {o.sellerBankAccount.bankName}</p>
              <p>STK: {o.sellerBankAccount.accountNumber}</p>
              <p>Chủ TK: {o.sellerBankAccount.accountHolderName}</p>
              {o.sellerBankAccount.branch && <p>Chi nhánh: {o.sellerBankAccount.branch}</p>}
            </div>
          )}
        </Card>

        {/* Timeline */}
        {o.statusHistory?.length > 0 && (
          <Card title="Lịch sử trạng thái">
            <div className="space-y-2">
              {o.statusHistory.map((h, i) => (
                <div key={i} className="flex gap-3 text-sm">
                  <span className="w-32 shrink-0 text-muted">{formatDate(h.createdAt)}</span>
                  <div>
                    <Badge tone={getStatusTone(h.newStatus)}>{getStatusLabel(h.newStatus)}</Badge>
                    {h.changedByName && (
                      <span className="ml-2 text-xs text-muted">bởi {h.changedByName}</span>
                    )}
                    {h.note && <p className="mt-0.5 text-xs text-muted">{h.note}</p>}
                  </div>
                </div>
              ))}
            </div>
          </Card>
        )}

        {o.note && (
          <Card title="Ghi chú">
            <p className="whitespace-pre-wrap text-sm text-muted">{o.note}</p>
          </Card>
        )}
        {o.cancellationReason && (
          <Card title="Lý do hủy">
            <p className="text-sm text-rose-700">{o.cancellationReason}</p>
          </Card>
        )}

        <ReturnPanel
          order={o}
          isBuyer={isBuyer}
          isSeller={isSeller}
          isAdmin={user?.role === 'Admin'}
          onChanged={invalidate}
        />

        {user?.role === 'Admin' && user.id !== o.buyerId && user.id !== o.sellerId && (
          <Input
            label="Lý do thao tác thay người dùng (bắt buộc với Admin)"
            onChange={(e) => setAdminReason(e.target.value)}
          />
        )}

        {/* Actions */}
        {error && <p className="text-sm text-rose-700">{error}</p>}

        {(o.paymentStatus === 'RefundPending' ||
          !['Completed', 'Cancelled', 'DeliveryFailed', 'Refunded', 'ReturnRequested', 'Returning', 'Returned', 'Disputed'].includes(
            o.status,
          )) && (
          <div className="space-y-3 rounded-2xl border border-line bg-white/80 p-4">
            <Input
              label="Ghi chú hành động"
              value={actionNote}
              onChange={(e) => setActionNote(e.target.value)}
              placeholder="Lý do / ghi chú (nếu cần)"
            />
            {isSeller && ['AwaitingPayment', 'PendingSellerConfirmation', 'Preparing', 'ReadyForShipment'].includes(o.status) && (
              <div>
                <Select
                  label="Lý do (nếu từ chối hoặc hủy đơn)"
                  value={rejectReasonCode}
                  onChange={(e) => setRejectReasonCode(e.target.value as OrderRejectReason)}
                >
                  {Object.entries(ORDER_REJECT_REASON_LABELS).map(([code, label]) => (
                    <option key={code} value={code}>
                      {label}
                    </option>
                  ))}
                </Select>
                {rejectReasonCode === 'Other' && (
                  <p className="mt-1 text-xs text-muted">
                    Vui lòng nhập lý do cụ thể vào ô "Ghi chú hành động" ở trên.
                  </p>
                )}
              </div>
            )}
            <div className="flex flex-wrap gap-2">
              {/* Buyer actions */}
              {isBuyer && o.status === 'Shipping' && (
                <Button onClick={() => confirmDeliveredM.mutate()} disabled={confirmDeliveredM.isPending}>
                  {confirmDeliveredM.isPending ? 'Đang xác nhận...' : 'Xác nhận đã nhận hàng'}
                </Button>
              )}
              {isBuyer && o.status === 'Delivered' && (
                <Button onClick={() => completeM.mutate()} disabled={completeM.isPending}>
                  {completeM.isPending ? 'Đang xác nhận...' : 'Xác nhận đã nhận hàng'}
                </Button>
              )}
              {isBuyer && o.paymentStatus === 'RefundPending' && (
                <Button onClick={() => confirmRefundM.mutate()} disabled={confirmRefundM.isPending}>
                  Tôi đã nhận tiền hoàn
                </Button>
              )}
              {isSeller && ['Preparing', 'ReadyForShipment'].includes(o.status) && (
                <Button
                  variant="danger"
                  onClick={() => sellerCancelM.mutate()}
                  disabled={sellerCancelM.isPending || (rejectReasonCode === 'Other' && !actionNote.trim())}
                >
                  Hủy đơn
                </Button>
              )}
              {isBuyer && ['AwaitingPayment', 'PendingSellerConfirmation'].includes(o.status) &&
                !(o.status === 'AwaitingPayment' && o.paymentStatus === 'AwaitingConfirmation') && (
                <Button variant="danger" onClick={() => cancelM.mutate()} disabled={cancelM.isPending}>
                  Hủy đơn
                </Button>
              )}

              {/* Seller actions */}
              {isSeller && o.status === 'AwaitingPayment' && o.paymentStatus === 'AwaitingConfirmation' && (
                <Button onClick={() => confirmPaymentM.mutate()} disabled={confirmPaymentM.isPending}>
                  Xác nhận thanh toán
                </Button>
              )}
              {isSeller && o.status === 'PendingSellerConfirmation' && (
                <>
                  <Button onClick={() => confirmM.mutate()} disabled={confirmM.isPending}>
                    Xác nhận đơn
                  </Button>
                  <Button
                    variant="danger"
                    onClick={() => rejectM.mutate()}
                    disabled={rejectM.isPending || (rejectReasonCode === 'Other' && !actionNote.trim())}
                  >
                    Từ chối
                  </Button>
                </>
              )}
              {isSeller && o.status === 'Preparing' && (
                <Button onClick={() => markPreparedM.mutate()} disabled={markPreparedM.isPending}>
                  Đã chuẩn bị hàng
                </Button>
              )}
              {isSeller && o.status === 'ReadyForShipment' && (
                <Button onClick={() => setShowHandoverModal(true)}>
                  Bàn giao cho vận chuyển
                </Button>
              )}
              {isSeller && ['AwaitingPayment', 'PendingSellerConfirmation'].includes(o.status) && (
                <Button
                  variant="danger"
                  onClick={() => rejectM.mutate()}
                  disabled={rejectM.isPending || (rejectReasonCode === 'Other' && !actionNote.trim())}
                >
                  Từ chối / Hủy đơn
                </Button>
              )}
              {isSeller && o.status === 'Shipping' && (
                <>
                  {user?.role === 'Admin' && (
                    <Button onClick={() => confirmDeliveredM.mutate()} disabled={confirmDeliveredM.isPending}>
                      {confirmDeliveredM.isPending ? 'Đang xác nhận...' : 'Xác nhận đã giao (Admin)'}
                    </Button>
                  )}
                  <Button variant="danger" onClick={() => failDeliveryM.mutate()} disabled={failDeliveryM.isPending}>
                    Giao thất bại
                  </Button>
                </>
              )}
            </div>
          </div>
        )}
      </div>

      {/* Handover Modal */}
      {showHandoverModal && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 p-4">
          <div className="w-full max-w-md space-y-4 rounded-2xl border border-line bg-surface p-6 shadow-xl">
            <h2 className="font-display text-xl text-ink">Bàn giao đơn hàng</h2>
            <Input
              label="Tên người giao *"
              value={handoverForm.deliveryPersonName}
              onChange={(e) => setHandoverForm((f) => ({ ...f, deliveryPersonName: e.target.value }))}
              error={handoverFieldErrors.deliveryPersonName}
              required
            />
            <Input
              label="Số điện thoại *"
              value={handoverForm.deliveryPersonPhone}
              onChange={(e) => setHandoverForm((f) => ({ ...f, deliveryPersonPhone: e.target.value }))}
              error={handoverFieldErrors.deliveryPersonPhone}
              required
            />
            <Select
              label="Đơn vị vận chuyển *"
              value={carrierPreset}
              onChange={(e) => {
                setCarrierPreset(e.target.value)
                if (e.target.value !== OTHER_DELIVERY_COMPANY) setCustomCompany('')
              }}
              error={carrierPreset === OTHER_DELIVERY_COMPANY ? undefined : handoverFieldErrors.deliveryCompany}
              required
            >
              <option value="">Chọn đơn vị</option>
              {DELIVERY_COMPANIES.map((name) => (
                <option key={name} value={name}>
                  {name}
                </option>
              ))}
              <option value={OTHER_DELIVERY_COMPANY}>Khác</option>
            </Select>
            {carrierPreset === OTHER_DELIVERY_COMPANY && (
              <Input
                label="Tên đơn vị khác *"
                value={customCompany}
                onChange={(e) => setCustomCompany(e.target.value)}
                error={handoverFieldErrors.deliveryCompany}
                placeholder="Nhập tên đơn vị vận chuyển"
                required
              />
            )}
            <Input
              label="Biển số xe"
              value={handoverForm.vehicleNumber}
              onChange={(e) => setHandoverForm((f) => ({ ...f, vehicleNumber: e.target.value }))}
            />
            <Input
              label="Mã vận đơn"
              value={handoverForm.trackingCode}
              onChange={(e) => setHandoverForm((f) => ({ ...f, trackingCode: e.target.value }))}
            />
            <Input
              label="Ghi chú"
              value={handoverForm.deliveryNote}
              onChange={(e) => setHandoverForm((f) => ({ ...f, deliveryNote: e.target.value }))}
            />
            <Input
              label="Thời gian dự kiến giao"
              type="datetime-local"
              value={handoverForm.estimatedDeliveryFrom}
              onChange={(e) => setHandoverForm((f) => ({ ...f, estimatedDeliveryFrom: e.target.value }))}
            />
            {handoverError && <p className="text-sm text-rose-700">{handoverError}</p>}
            <div className="flex gap-3">
              <Button onClick={submitHandover} disabled={handOverM.isPending}>
                {handOverM.isPending ? 'Đang gửi...' : 'Xác nhận bàn giao'}
              </Button>
              <Button
                variant="ghost"
                onClick={() => {
                  if (handOverM.isPending) return
                  setShowHandoverModal(false)
                  resetHandoverForm()
                }}
              >
                Hủy
              </Button>
            </div>
          </div>
        </div>
      )}
    </Section>
  )
}

function Card({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <div className="rounded-2xl border border-line bg-white/80 p-4">
      <h3 className="mb-3 font-display text-lg text-ink">{title}</h3>
      {children}
    </div>
  )
}
