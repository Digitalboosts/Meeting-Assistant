import { LegalPage, H2 } from "@/components/Legal";
import { company } from "@/lib/site";

export const metadata = { title: "Contact Us | Meeting Assistant" };

export default function Contact() {
  return (
    <LegalPage title="Contact Us" updated="14 December 2026">
      <p>We&apos;re happy to help with anything about your account, billing or the app.</p>
      <H2>Reach us</H2>
      <ul className="space-y-2">
        <li>
          <strong className="text-fg">Business:</strong> {company.legalName}
        </li>
        <li>
          <strong className="text-fg">Email:</strong>{" "}
          <a href={`mailto:${company.supportEmail}`}>{company.supportEmail}</a>
        </li>
        <li>
          <strong className="text-fg">Phone:</strong> {company.phone}
        </li>
        <li>
          <strong className="text-fg">Address:</strong> {company.address}, {company.country}
        </li>
      </ul>
      <p>We typically reply within 1–2 business days.</p>
    </LegalPage>
  );
}
