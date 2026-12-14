#!/bin/bash

if [ -z "$1" ]; then
	declare -a dir="$(pwd)/DigglesMods"
else
	declare -a dir=$1
fi

if ! [[ -d "$dir" ]]; then
	if ! [[ -f "$dir" ]]; then
		read -p "Starting clone process. Create directory $dir? (y/n) " -r
		if [[ $REPLY =~ ^[Yy]$ ]]; then
			mkdir -p $dir
		fi
	fi
fi

SCRIPT_DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" && pwd )"
#all currently available mods (read from mod-names.txt)
IFS=$',' read -d '' -r -a repoNames < $SCRIPT_DIR/mod-names.txt
	
if [ -d "$dir" ] ; then
	cd "$dir" #change to the directory provided (relative to the script)
	read -p "Cloning all mods into '$(pwd)' Are you sure? (y/n) " -r
	if [[ $REPLY =~ ^[Yy]$ ]]; then
		echo "Cloning.."

		## all repo names
		declare -a repoBase="https://github.com/DigglesMods"

		## clone every repo
		for entry in "${repoNames[@]}"
		do
			entry="${entry//[$'\r\n']}"
			repo="${entry%%=*}"
			#"Name=owner/repository": mod maintained by its author in another repository
			if [[ "$entry" == *=* ]]; then
				url="https://github.com/${entry#*=}.git"
			else
				url="$repoBase/$repo.git"
			fi
			#skip if directory exists
			if [ ! -d "$repo" ]; then
				git clone "$url" "$repo"
			#else
			#	echo "Directory already exists. Pulling $repoBase/$repo.git in $repo instead..."
			#	cd $repo
			#	git pull 
			#	cd ..
			fi
		done
	fi
else
	echo "The chosen path is not a directory! Aborted."
fi
