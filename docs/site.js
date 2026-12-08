const languageButton = document.querySelector('#language');
const translations = [
  ['data-en', null],
  ['data-label-en', 'aria-label'],
  ['data-alt-en', 'alt'],
].flatMap(([source, attribute]) =>
  Array.from(document.querySelectorAll('[' + source + ']'), element => ({
    element,
    attribute,
    english: element.getAttribute(source),
    chinese: attribute ? element.getAttribute(attribute) : element.textContent,
  }))
);

function setLanguage(english) {
  document.documentElement.lang = english ? 'en' : 'zh-Hans';
  document.title = english ? 'StickyNotes · Desktop notes for Windows' : 'StickyNotes · Windows 桌面便签';
  languageButton.textContent = english ? '简体中文' : 'English';
  languageButton.lang = english ? 'zh-Hans' : 'en';

  for (const { element, attribute, english: en, chinese: zh } of translations) {
    if (attribute) {
      element.setAttribute(attribute, english ? en : zh);
    } else {
      element.textContent = english ? en : zh;
    }
  }
}

languageButton.addEventListener('click', () => {
  setLanguage(document.documentElement.lang !== 'en');
});

const desktop = document.querySelector('#desktop');
const themes = document.querySelectorAll('[data-theme]');
for (const button of themes) {
  button.addEventListener('click', () => {
    desktop.dataset.theme = button.dataset.theme;
    for (const option of themes) {
      option.setAttribute('aria-pressed', String(option === button));
    }
  });
}

const note = document.querySelector('#note');
function setFaded(faded) {
  note.classList.toggle('is-faded', faded);
  note.setAttribute('aria-pressed', String(faded));
}

note.addEventListener('pointerenter', event => {
  if (event.pointerType === 'mouse' || event.pointerType === 'pen') setFaded(true);
});
note.addEventListener('pointerleave', event => {
  if (event.pointerType === 'mouse' || event.pointerType === 'pen') setFaded(false);
});
note.addEventListener('click', event => {
  if (event.detail === 0 || !event.pointerType || event.pointerType === 'touch') {
    setFaded(!note.classList.contains('is-faded'));
  }
});

const toast = document.querySelector('#toast');
let dismissTimer;
document.querySelector('#reminder').addEventListener('click', () => {
  clearTimeout(dismissTimer);
  toast.classList.add('is-visible');
  toast.removeAttribute('aria-hidden');
  dismissTimer = setTimeout(() => {
    toast.classList.remove('is-visible');
    toast.setAttribute('aria-hidden', 'true');
  }, 3600);
});
