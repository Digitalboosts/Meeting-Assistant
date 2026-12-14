import { LegalPage, H2 } from "@/components/Legal";
import { company, site } from "@/lib/site";

export const metadata = { title: "Terms of Service | Meeting Assistant" };

export default function Terms() {
  return (
    <LegalPage title="Terms of Service" updated="14 December 2026">
      <p>
        These Terms govern your use of {site.name} (the &quot;Service&quot;), operated by {company.legalName}. By
        creating an account or using the Service, you agree to these Terms.
      </p>

      <H2>1. The Service</H2>
      <p>
        {site.name} transcribes meeting audio you capture on your own device and returns AI-generated suggestions
        using Google Gemini. Suggestions are informational only and may be inaccurate; you are responsible for what
        you say and do in your meetings.
      </p>

      <H2>2. Acceptable use &amp; consent</H2>
      <p>
        You must comply with all laws and with the terms of any meeting platform you use. In many places it is
        illegal to record or transcribe others without their knowledge or consent. You are solely responsible for
        obtaining any consent required before transcribing a meeting. Do not use the Service to deceive, defraud,
        cheat in examinations or assessments, or violate the rights of others.
      </p>

      <H2>3. Accounts</H2>
      <p>
        You are responsible for your account credentials and all activity under your account. You must be at least
        18 years old.
      </p>

      <H2>4. Subscriptions &amp; billing</H2>
      <p>
        Paid plans are billed in advance on a recurring basis through Razorpay until cancelled. Prices are shown on
        the pricing page. Usage limits apply per plan. See our{" "}
        <a href="/refund">Cancellation &amp; Refund Policy</a>.
      </p>

      <H2>5. Intellectual property</H2>
      <p>The Service and its content are owned by {company.legalName}. Your documents and transcripts remain yours.</p>

      <H2>6. Disclaimers &amp; liability</H2>
      <p>
        The Service is provided &quot;as is&quot; without warranties. To the maximum extent permitted by law,
        {" "}{company.legalName} is not liable for any indirect or consequential damages, and total liability is
        limited to the amount you paid in the previous three months.
      </p>

      <H2>7. Termination</H2>
      <p>We may suspend or terminate accounts that violate these Terms. You may stop using the Service at any time.</p>

      <H2>8. Contact</H2>
      <p>
        Questions about these Terms: <a href={`mailto:${company.supportEmail}`}>{company.supportEmail}</a>.
      </p>
    </LegalPage>
  );
}
