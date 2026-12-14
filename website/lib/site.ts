// Central place for links, prices and copy that change between releases.
export const site = {
  name: "Meeting Assistant",
  tagline: "Hear the question. See the answer.",
  description:
    "A private Windows companion for calls. It listens to what your meeting plays, transcribes it with Google Gemini, and streams grounded answers into a popup that stays out of your screen share.",
  // TODO: point this at your hosted MeetingAssistant-win-x64-portable.zip
  downloadUrl: "#download",
  apiKeyUrl: "https://aistudio.google.com/apikey",
};

// TODO: fill these with your REAL business details before going live. Razorpay
// checks that these match your account during activation, and the legal pages use them.
export const company = {
  legalName: "[Your Registered Business Name]",
  supportEmail: "support@example.com",
  phone: "[Your phone number]",
  address: "[Your registered business address]",
  country: "India",
};

// TODO: replace the placeholder amounts and checkout links with your real ones.
export const pricing = {
  currency: "₹",
  locale: "en-IN",
  monthly: { price: 499, checkoutUrl: "#pricing" },
  yearly: { price: 3999, checkoutUrl: "#pricing" },
  features: [
    "Live transcription in English, Hindi & Hinglish",
    "Private popup hidden from screen share",
    "Answers grounded in your resume, JD & notes",
    "Fact check on every number",
    "Utterance and Live modes",
    "Manual or automatic answers",
    "Separate answer window & Ask anything",
    "Updates while your plan is active",
  ],
};

export const formatPrice = (n: number) =>
  `${pricing.currency}${Math.round(n).toLocaleString(pricing.locale)}`;

export const yearlySavingsPct = Math.round((1 - pricing.yearly.price / (pricing.monthly.price * 12)) * 100);
