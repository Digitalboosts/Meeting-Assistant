# Meeting Assistant website

Landing page for the Meeting Assistant Windows app. Next.js 16 (App Router), Tailwind CSS v4, Motion.

```bash
cd website
npm install
npm run dev      # http://localhost:3000
npm run build && npm start
```

- Links, prices and the plan feature list live in `lib/site.ts`. Before you deploy, set the real `monthly`/`yearly` prices, their `checkoutUrl`s, and `downloadUrl`.
- Light and dark themes: follows the visitor's system setting, with a toggle in the nav (saved in localStorage). Colors are CSS variables in `app/globals.css`; wrap anything that must stay dark (product mockups) in `.force-dark`.
- Sections are in `components/`. The animated hero demo is `components/LiveDemo.tsx`; edit `SCENARIOS` to change the example questions.
- Fully static (`○` routes), so it deploys as-is to Vercel, Netlify or any static host.
