<script setup>
import DefaultTheme from 'vitepress/theme'
import HoverCard from './HoverCard.vue'
import MermaidViewer from './MermaidViewer.vue'

const { Layout } = DefaultTheme
</script>

<template>
  <Layout>
    <template #layout-bottom>
      <HoverCard />
      <MermaidViewer />
    </template>
  </Layout>
</template>
