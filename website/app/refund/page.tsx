import { LegalPage, H2 } from "@/components/Legal";
import { company, site } from "@/lib/site";

export const metadata = { title: "Cancellation & Refund Policy | Meeting Assistant" };

export default function Refund() {
  return (
    <LegalPage title="Cancellation & Refund Policy" updated="14 December 2026">
      <H2>Cancellation</H2>
      <p>
        You can cancel your {site.name} subscription anytime from Dashboard → Plan &amp; billing. Cancellation takes
        effect at the end of your current billing period; you keep access until then, and you are not charged again.
      </p>

      <H2>Refunds</H2>
      <p>
        Subscription fees are generally non-refundable once a billing period has started, because the Service
        provides a free trial to evaluate it before paying. If you were charged in error, or the Service was
        materially unavailable for an extended period, contact us within 7 days of the charge and we will review a
        pro-rated refund in good faith.
      </p>

      <H2>How to request</H2>
      <p>
        Email <a href={`mailto:${company.supportEmail}`}>{company.supportEmail}</a> from your account email with your
        payment reference. Approved refunds are returned to the original payment method via Razorpay within 5–7
        business days.
      </p>
    </LegalPage>
  );
}
