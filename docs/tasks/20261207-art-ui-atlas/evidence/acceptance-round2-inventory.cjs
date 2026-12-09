const fs=require('fs'),path=require('path'),cp=require('child_process'),crypto=require('crypto');
const read=p=>fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'');
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex');
function walk(p){return fs.readdirSync(p,{withFileTypes:true}).flatMap(e=>e.isDirectory()?walk(p+'/'+e.name):[p+'/'+e.name]);}
const contains=(a,b)=>a===b||b.startsWith(a+'/');
const base='Packages/com.ember/Templates~',out=[];
for(const id of fs.readdirSync(base).filter(id=>fs.existsSync(base+'/'+id+'/template.json'))){
 const root=base+'/'+id,files=walk(root+'/Assets'),metas=files.filter(p=>p.endsWith('.meta'));
 const byGuid=new Map(),dup=[];
 for(const p of metas){const m=read(p).match(/^guid: (\w+)/m);if(m){if(byGuid.has(m[1]))dup.push(m[1]);byGuid.set(m[1],p.slice(0,-5));}}
 const rules=read(root+'/Assets/Ember/Editor/SOs/EmberArtResourceRules.asset');
 const toLocal=p=>root+'/'+p;
 const groupSection=rules.split('  atlasGroups:')[1];
 const groupIds=[...groupSection.matchAll(/      guid: (\w+)/g)].map(m=>m[1]);
 const groupPaths=groupIds.map(g=>byGuid.get(g));
 const scans=[...rules.split('  scanRoots:')[1].split('  atlasGroups:')[0].matchAll(/    guid: (\w+)/g)].map(m=>byGuid.get(m[1]));
 // Importer-based complete inventory, independently of source extension allowlists.
 const textures=metas.filter(p=>/^TextureImporter:/m.test(read(p))).map(p=>p.slice(0,-5));
 const candidates=textures.filter(p=>p.includes('/Atlas/')&&scans.some(r=>r&&contains(r,p)));
 const atlases=files.filter(p=>p.endsWith('.spriteatlas')).map(p=>{
 const t=read(p),refs=[...(t.split('    packables:')[1]||'').split('    bindAsDefault:')[0].matchAll(/guid: (\w+)/g)].map(m=>m[1]);
 return {path:p,refs:refs.map(g=>byGuid.get(g)||'UNRESOLVED:'+g),guid:read(p+'.meta').match(/^guid: (\w+)/m)[1],sha:hash(p)};
 });
 const results=candidates.map(p=>({path:p,groups:groupPaths.filter(r=>r&&contains(r,p)),atlases:atlases.filter(a=>a.refs.some(r=>contains(r,p))).map(a=>a.path),sprite:/\btextureType: 8\b/.test(read(p+'.meta'))}));
 const expected=[
 ['b4e75c0da65a4fc41a0a5d86290b7aac','Assets/GameResource/Resources/UI/Module/UIFoundation/Atlas/BuiPilot/Checkmark.png'],
 ['689868554b75ffe41b86563ef4a1cce5','Assets/GameResource/Resources/UI/Module/UIFoundation/StaticTexture/BuiPilot/Progress.png']];
 if(id==='source3d-2p5d')expected.push(['777a94c00b07afe41bceb6a276f54375','Assets/GameResource/Resources/UI/Module/SceneUI/Atlas/EventBubbles/UI_Main_EventBubble_Finish_Light.png'],['ca0477f23d921024db616bf1bf92a53c','Assets/GameResource/Resources/UI/Module/SceneUI/Atlas/EventBubbles/UI_Main_Event_Build_Bubble.png']);
 const mappings=expected.map(([guid,rel])=>{
 const actual=byGuid.get(guid),original=rel.replace('/StaticTexture/BuiPilot/Progress','/Atlas/BuiPilot/Progress').replace('/Atlas/EventBubbles/','/Atlas/');
 const old=root+'/'+original;
 const before=cp.spawnSync('git',['show','HEAD:'+old],{encoding:null,maxBuffer:10000000});
 const beforeMeta=cp.spawnSync('git',['show','HEAD:'+old+'.meta'],{encoding:null,maxBuffer:1000000});
 return{guid,actual,expected:toLocal(rel),correct:actual===toLocal(rel),sourceSameAsHEAD:before.status===0&&fs.readFileSync(actual).equals(before.stdout),metaSameAsHEAD:beforeMeta.status===0&&fs.readFileSync(actual+'.meta').equals(beforeMeta.stdout),original,oldPathGone:original===rel||!fs.existsSync(old),
 consumers:files.filter(p=>/\.(prefab|cs|asset|unity)$/.test(p)).filter(p=>read(p).includes(guid)).map(p=>p.slice(root.length+1))};
 });
 out.push({id,version:JSON.parse(read(root+'/template.json')).version,textureImporterCount:textures.length,scanRoots:scans,atlasCandidateCount:candidates.length,atlasCount:atlases.length,groupCount:groupPaths.length,duplicateGuids:dup,violations:results.filter(c=>c.groups.length!==1||c.atlases.length!==1||!c.sprite),mappings,atlases,candidates:results});
}
const record={observed:new Date().toISOString(),method:'all TextureImporter metas; folder GUID group resolution; every serialized atlas packable expanded; no extension allowlist',templates:out};
fs.writeFileSync('docs/tasks/20261207-art-ui-atlas/evidence/acceptance-round2-inventory.json',JSON.stringify(record,null,2));
console.log(JSON.stringify(out.map(t=>({id:t.id,version:t.version,candidates:t.atlasCandidateCount,atlases:t.atlasCount,groups:t.groupCount,violations:t.violations.length,duplicates:t.duplicateGuids.length,mappings:t.mappings.map(m=>({guid:m.guid,correct:m.correct,sourceSame:m.sourceSameAsHEAD,metaSame:m.metaSameAsHEAD,oldPathGone:m.oldPathGone,consumers:m.consumers}))})),null,2));

