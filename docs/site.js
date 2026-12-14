const preview = document.querySelector('#gallery');
const descriptions = {
  automate: 'Registration workflow in the DROIDLINK editor',
  control: 'Live emulator session with the offline registration app',
  devices: 'German device selection in light mode'
};
const choices = document.querySelectorAll('[data-image]');
for(const button of choices) {
  button.addEventListener('click', () => {
    for(const item of choices) item.setAttribute('aria-pressed',String(item===button));
    const key=button.dataset.image;
    preview.href='assets/'+key+'.png';
    preview.firstElementChild.src=preview.href;
    preview.firstElementChild.alt=descriptions[key];
  });
}
const copy=document.querySelector('#copy');
copy.addEventListener('click',async()=>{
  try{
    await navigator.clipboard.writeText(document.querySelector('code').textContent);
    copy.textContent='Copied';
  }catch{
    copy.textContent='Select the text to copy';
  }
});
