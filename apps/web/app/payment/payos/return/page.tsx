"use client";

import Link from "next/link";
import { Suspense, useEffect, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { Alert, Button, Card, CardContent, CardHeader, CardTitle, KeyValueRow } from "@/components/ui";
import { buttonStyles } from "@/components/ui-styles";
import { topupHistoryPath } from "@/lib/topup-navigation";

const FORM_PREVIEW_RESUME_KEY = "formauto.formPreviewResume";
const FORM_PREVIEW_RESUME_EVENT_KEY = "formauto.formPreviewResumeEvent";
const FORM_PREVIEW_RESUME_CHANNEL = "formauto.formPreviewResume";

export default function PayosReturnPage() {
  return (
    <Suspense fallback={<PaymentResultShell title="Đang đọc kết quả thanh toán" />}>
      <PayosReturnContent />
    </Suspense>
  );
}

function PayosReturnContent() {
  const searchParams = useSearchParams();
  const orderCode = searchParams.get("orderCode") ?? "";

  return <PaymentResultShell title="Đang xác minh thanh toán" orderCode={/^\d{1,19}$/.test(orderCode) ? orderCode : ""} />;
}

function PaymentResultShell({
  title,
  orderCode = ""
}: {
  title: string;
  orderCode?: string;
}) {
  const router = useRouter();
  const [hasFormPreviewResume, setHasFormPreviewResume] = useState(false);

  useEffect(() => {
    setHasFormPreviewResume(Boolean(window.localStorage.getItem(FORM_PREVIEW_RESUME_KEY)));
  }, []);

  function returnToFormPreviewProgress() {
    const payload = JSON.stringify({ type: "form-preview-resume", at: Date.now() });
    window.localStorage.setItem(FORM_PREVIEW_RESUME_EVENT_KEY, payload);
    if (typeof BroadcastChannel !== "undefined") {
      const channel = new BroadcastChannel(FORM_PREVIEW_RESUME_CHANNEL);
      channel.postMessage(payload);
      channel.close();
    }

    window.close();
    window.setTimeout(() => {
      router.push("/dashboard/forms?resume=form-preview");
    }, 150);
  }

  return (
    <main className="min-h-dvh bg-background px-4 py-6 sm:px-5 sm:py-10">
      <div className="mx-auto max-w-2xl space-y-5">
        <Card>
          <CardHeader>
            <CardTitle>{title}</CardTitle>
          </CardHeader>
          <CardContent className="space-y-4">
            <Alert>
              Số dư sẽ cập nhật sau khi hệ thống xác minh thanh toán. Bạn có thể xem kết quả trong lịch sử nạp.
            </Alert>
            {orderCode && <KeyValueRow label="Mã tham chiếu từ liên kết" value={orderCode} />}
            <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap">
              {hasFormPreviewResume && (
                <Button type="button" onClick={returnToFormPreviewProgress}>
                  Quay lại tạo bản xem trước
                </Button>
              )}
              <Link className={buttonStyles()} href={topupHistoryPath}>
                Xem lịch sử nạp
              </Link>
              <Link className={buttonStyles({ variant: "secondary" })} href="/dashboard">
                Về tổng quan
              </Link>
            </div>
          </CardContent>
        </Card>
      </div>
    </main>
  );
}
