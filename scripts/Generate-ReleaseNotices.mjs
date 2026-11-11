import fs from 'node:fs';
import path from 'node:path';
const [assetsFile,packagesRoot,output]=process.argv.slice(2);
if(!assetsFile||!packagesRoot||!output)throw Error('Usage: Generate-ReleaseNotices assets packages output');
const assets=JSON.parse(fs.readFileSync(assetsFile,'utf8'));
let text='Lead Desk portable edition — third-party dependency notices\n\nMicrosoft runtime licensing and notices are also included in runtime/LICENSE.txt and runtime/ThirdPartyNotices.txt.\n\n';
for(const [name,lib] of Object.entries(assets.libraries)){
 if(lib.type!=='package')continue;
 const directory=path.resolve(packagesRoot,lib.path);const boundary=path.resolve(packagesRoot)+path.sep;
 if(!directory.startsWith(boundary))throw Error('Invalid package directory');
 const spec=(lib.files||[]).find(f=>f.endsWith('.nuspec'));
 const xml=spec?fs.readFileSync(path.join(directory,spec),'utf8'):'';
 text+='='.repeat(72)+'\n'+name+'\n';
 for(const tag of ['license','licenseUrl','projectUrl','copyright']){const m=xml.match(new RegExp('<'+tag+'(?: [^>]*)?>([\\s\\S]*?)</'+tag+'>'));if(m)text+=tag+': '+m[1]+'\n';}
 const notices=(lib.files||[]).filter(f=>/(^|\/)(licen[cs]e[^/]*|notice[^/]*|copying[^/]*|thirdpartynotices[^/]*)$/i.test(f)&&!f.endsWith('.dll'));
 for(const file of notices){const p=path.join(directory,file);if(fs.existsSync(p)&&fs.statSync(p).size<500000)text+='\n'+file+'\n'+fs.readFileSync(p,'utf8')+'\n';}
 text+='\n';
}
fs.writeFileSync(output,text);
console.log('Included notices for '+Object.values(assets.libraries).filter(l=>l.type==='package').length+' dependencies.');
