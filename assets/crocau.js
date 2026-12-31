(() => {
  'use strict';
  const $ = (s, root=document) => root.querySelector(s);
  const $$ = (s, root=document) => [...root.querySelectorAll(s)];

  // Ambient embers: decorative only; reduced-motion users receive a static background.
  const emberHost = $('.embers');
  if (emberHost && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    for (let i=0; i<24; i++) {
      const dot = document.createElement('i');
      dot.className = 'ember';
      dot.style.setProperty('--x', `${Math.random()*100}%`);
      dot.style.setProperty('--t', `${7 + Math.random()*10}s`);
      dot.style.setProperty('--drift', `${-70 + Math.random()*140}px`);
      dot.style.animationDelay = `${Math.random()*12}s`;
      emberHost.appendChild(dot);
    }
  }

  const menuButton = $('.menu-toggle');
  const mobilePanel = $('.mobile-panel');
  if (menuButton && mobilePanel) {
    menuButton.addEventListener('click', () => {
      const expanded = menuButton.getAttribute('aria-expanded') === 'true';
      menuButton.setAttribute('aria-expanded', String(!expanded));
      mobilePanel.classList.toggle('open', !expanded);
    });
    $$('a', mobilePanel).forEach(a => a.addEventListener('click', () => {
      mobilePanel.classList.remove('open'); menuButton.setAttribute('aria-expanded','false');
    }));
  }

  const revealItems = $$('.reveal');
  if ('IntersectionObserver' in window && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    const io = new IntersectionObserver(entries => entries.forEach(entry => {
      if (entry.isIntersecting) { entry.target.classList.add('visible'); io.unobserve(entry.target); }
    }), {threshold: .12});
    revealItems.forEach(el => io.observe(el));
  } else revealItems.forEach(el => el.classList.add('visible'));

  // Gallery fallbacks are intentional until the real five screenshots are uploaded.
  $$('.shot').forEach(card => {
    const img = $('img', card);
    if (img) {
      img.addEventListener('error', () => card.classList.add('missing'), {once:true});
      img.addEventListener('load', () => card.classList.remove('missing'), {once:true});
    }
    card.addEventListener('click', () => {
      if (!img || !img.complete || !img.naturalWidth) return;
      const box = $('.lightbox'); const big = $('img', box);
      big.src = img.src; big.alt = img.alt; box.classList.add('open'); box.setAttribute('aria-hidden','false');
      document.body.style.overflow='hidden';
    });
  });
  const lightbox = $('.lightbox');
  const closeLightbox = () => { if (!lightbox) return; lightbox.classList.remove('open'); lightbox.setAttribute('aria-hidden','true'); document.body.style.overflow=''; };
  if (lightbox) {
    $('.lightbox-close', lightbox).addEventListener('click', closeLightbox);
    lightbox.addEventListener('click', e => { if(e.target === lightbox) closeLightbox(); });
    document.addEventListener('keydown', e => { if(e.key === 'Escape') closeLightbox(); });
  }

  // Hide direct-download links until the matching build has been uploaded.
  $$('.download-option').forEach(async link => {
    try {
      const response = await fetch(link.href, { method: 'HEAD', cache: 'no-store' });
      if (!response.ok) {
        link.classList.add('is-pending');
        link.setAttribute('aria-disabled', 'true');
        link.removeAttribute('download');
        link.addEventListener('click', event => event.preventDefault());
      }
    } catch (_) {
      // During local preview the server may not support HEAD; leave the link usable.
    }
  });

  // If the local gameplay file has not been uploaded yet, keep the designed placeholder visible.
  const gameplay = $('#gameplay-video');
  const videoPlaceholder = $('.video-placeholder');
  if (gameplay && videoPlaceholder) {
    gameplay.addEventListener('loadeddata', () => { videoPlaceholder.hidden = true; gameplay.hidden = false; });
    gameplay.addEventListener('error', () => { gameplay.hidden = true; videoPlaceholder.hidden = false; });
    gameplay.load();
  }

  const toTop = $('.to-top');
  const onScroll = () => { if (toTop) toTop.classList.toggle('visible', window.scrollY > 650); };
  window.addEventListener('scroll', onScroll, {passive:true}); onScroll();
  if (toTop) toTop.addEventListener('click', () => window.scrollTo({top:0,behavior:'smooth'}));

  // Language selector keeps the same Crocau section path in each locale.
  const language = $('#language-select');
  if (language) language.addEventListener('change', () => { window.location.href = `/${language.value}/crocau/`; });
})();
