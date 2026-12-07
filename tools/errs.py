import sys,re
seen=[]
for line in sys.stdin:
    if " error " not in line and "Build succeeded" not in line: continue
    line=re.sub(r"\s\[[^\]]*\]\s*$","",line.strip())
    line=re.sub(r"^.*[\/]([^\/]+\.cs\()",r"\1",line)
    if line not in seen: seen.append(line)
for l in seen[:int(sys.argv[1]) if len(sys.argv)>1 else 80]: print(l)
print(f"-- {sum(1 for l in seen if ' error ' in l)} distinct errors")
