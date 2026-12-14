import { LegalPage, H2 } from "@/components/Legal";
import { company, site } from "@/lib/site";

export const metadata = { title: "Privacy Policy | Meeting Assistant" };

export default function Privacy() {
  return (
    <LegalPage title="Privacy Policy" updated="14 December 2026">
      <p>
        This policy explains how {company.legalName} collects and uses personal data when you use {site.name}.
      </p>

      <H2>Data we collect</H2>
      <p>
        Account data (name, email, hashed password), subscription and payment metadata (handled by Razorpay — we do
        not store card details), configuration you enter (model choices, languages, and any resume / job-description
        text you add), and usage counts (answers and transcription seconds per day).
      </p>

      <H2>Meeting audio &amp; transcripts</H2>
      <p>
        Audio captured on your device is sent to our servers only to be transcribed and answered via Google Gemini,
        then discarded. We do not retain meeting audio. Transcripts are processed in memory and are not stored on our
        servers beyond what is needed to return a result.
      </p>

      <H2>Third parties</H2>
      <p>
        We share data with processors who make the Service work: Google (Gemini API, for transcription and answers),
        Razorpay (payments), and our hosting/database provider. Text you submit for answers is processed by Google
        under its API terms.
      </p>

      <H2>Retention &amp; your rights</H2>
      <p>
        We keep account and billing records while your account is active and as required by law. You can edit or
        delete your configuration from the dashboard, and request account deletion by emailing{" "}
        <a href={`mailto:${company.supportEmail}`}>{company.supportEmail}</a>.
      </p>

      <H2>Security</H2>
      <p>Passwords are hashed, sessions are signed, and the Gemini key is held server-side only and never shipped to clients.</p>

      <H2>Contact</H2>
      <p>
        {company.legalName}, {company.address}. Email:{" "}
        <a href={`mailto:${company.supportEmail}`}>{company.supportEmail}</a>.
      </p>
    </LegalPage>
  );
}
